using AirportOperationsSim.Models;
using ReteCore;

namespace AirportOperationsSim.Rules;

public static class MasterAirportRules
{
    public static void RegisterAllRules(ReteEngine.ReteEngine engine, Action<string> log)
    {
        Func<Token, Flight, bool> activeFlightsInTerminal = (token, flight) =>
            (flight.Status == "Landed" || flight.Status == "Gated") &&
            !string.IsNullOrEmpty(flight.AssignedGateId) &&
            flight.AssignedGateId.StartsWith(token.Get<Terminal>("TM").TerminalName.Last().ToString());

        // 1. MULTI-JUSTIFICATION TMS #1: Terminal Capacity Ground-Stop
        engine.Begin("CapacityGroundStopRule")
            .Priority(100)
            .Where<Terminal>("TM")
            .Group<Flight>("AllFlights")
                .Where(activeFlightsInTerminal)
                .Count<Flight>("ActiveFlightCount")
            .Having(t => t.Get<int>("ActiveFlightCount") >= t.Get<Terminal>("TM").MaxCapacity)
            .CtxThen(ctx =>
            {
                var terminal = ctx.Match.Get<Terminal>("TM");
                int count = ctx.Match.Get<int>("ActiveFlightCount");
                var directive = TerminalHoldDirective.ForTerminal(
                    terminal.TerminalName,
                    $"Capacity {count}/{terminal.MaxCapacity}");

                log($"[TMS-CAPACITY] Ground-stop justified for {terminal.TerminalName} ({directive.Reason})");
                ctx.InsertLogical(directive);
                ctx.Publish();
            });

        // 2. MULTI-JUSTIFICATION TMS #2: Severe Weather Ground-Stop
        engine.Begin("WeatherGroundStopRule")
            .Priority(95)
            .Where<WeatherCondition>("WX", w => w.Severity == "Severe")
            .CtxThen(ctx =>
            {
                var wx = ctx.Match.Get<WeatherCondition>("WX");
                var directive = TerminalHoldDirective.ForTerminal(
                    wx.TerminalName,
                    "Severe weather cell");

                log($"[TMS-WEATHER] Ground-stop justified for {wx.TerminalName} ({directive.Reason})");
                ctx.InsertLogical(directive);
                ctx.Publish();
            });

        // 3. TRANSITIVE TMS: Escalate TerminalHoldDirective -> AirportStatusAlert
        engine.Begin("EscalateHoldToAlert")
            .Priority(90)
            .Where<TerminalHoldDirective>("HOLD")
            .CtxThen(ctx =>
            {
                var hold = ctx.Match.Get<TerminalHoldDirective>("HOLD");
                var alert = AirportStatusAlert.ForTerminal(hold.TerminalName, "LEVEL-2 GROUND STOP");

                log($"[TMS-ESCALATE] {hold.TerminalName} escalated to {alert.AlertLevel}");
                ctx.InsertLogical(alert);
                ctx.Publish();
            });

        // 4. BETA JOIN + TMS CONSUMER: Hold EnRoute Flights When Alert Is Active
        engine.Begin("HoldIncomingFlightsOnAlert")
            .Priority(85)
            .Where<AirportStatusAlert>("ALERT")
            .And<Flight>("FL", (t, f) =>
                f.Status == "EnRoute" &&
                !string.IsNullOrEmpty(f.AssignedGateId) &&
                f.AssignedGateId.StartsWith(t.Get<AirportStatusAlert>("ALERT").TerminalName.Last().ToString()))
            .Then(t =>
            {
                var alert = t.Get<AirportStatusAlert>("ALERT");
                var flight = t.Get<Flight>("FL");
                log($"[HOLD PATTERN] {flight.FlightNumber} holding outside {alert.TerminalName} ({alert.AlertLevel})");
            });

        // 5. NEGATED PATTERN (.Not): Clear EnRoute Approach When No Alert & Gate Is Open
        engine.Begin("ClearApproachWhenSafe")
            .Priority(70)
            .Where<Flight>("FL", f => f.Status == "EnRoute" && !string.IsNullOrEmpty(f.AssignedGateId))
            .And<Gate>("GT", (t, g) => g.GateId == t.Get<Flight>("FL").AssignedGateId && g.IsOperational)
            .Not<AirportStatusAlert>("ALERT", (t, alert) =>
                t.Get<Flight>("FL").AssignedGateId.StartsWith(alert.TerminalName.Last().ToString()))
            .Then(t =>
            {
                var flight = t.Get<Flight>("FL");
                log($"[APPROACH OK] {flight.FlightNumber} cleared to land at Gate {flight.AssignedGateId}");
            });

        // 6. NEGATED PATTERN (.Not): Flag Landed Flights Missing Available Ground Crew
        engine.Begin("UnattendedLandedFlightAlert")
            .Priority(65)
            .Where<Flight>("FL", f => f.Status == "Landed" && !string.IsNullOrEmpty(f.AssignedGateId))
            .Not<GroundCrew>("GC", (t, crew) =>
                crew.IsAvailable &&
                crew.AssignedTerminal.EndsWith(t.Get<Flight>("FL").AssignedGateId[0]))
            .Then(t =>
            {
                var flight = t.Get<Flight>("FL");
                log($"[CREW WARNING] {flight.FlightNumber} landed at Gate {flight.AssignedGateId} with NO available ground crew!");
            });

        // 7. STANDALONE GROUPBY + HAVING + MAX: Live Delay Spike Monitor by Flight Status
        engine.Begin("StatusDelaySpikeMonitor")
            .Priority(50)
            .GroupBy<Flight, string>(f => f.Status, asKeyName: "FlightStatus")
            .Where<Flight>(f => !string.IsNullOrEmpty(f.AssignedGateId))
            .Max<Flight, int>(f => f.DelayMinutes, "WorstDelay")
            .Having(t => t.Get<int>("WorstDelay") >= 30)
            .Then(t =>
            {
                log($"[DELAY SPIKE] Worst delay in '{t.Get<string>("FlightStatus")}' bucket hit {t.Get<int>("WorstDelay")} mins!");
            });

        // 8. AUTOMATIC GATE ASSIGNMENT: Match waiting Landed flights (Gate == "") with any open Gate
        engine.Begin("AssignOpenGateToWaitingFlight")
            .Priority(75)
            .Where<Flight>("FL", f => f.Status == "Landed" && string.IsNullOrEmpty(f.AssignedGateId))
            .And<Gate>("GT", (_, g) => g.IsOperational && !g.IsOccupied)
            .Then(t =>
            {
                var flight = t.Get<Flight>("FL");
                var gate = t.Get<Gate>("GT");

                gate.IsOccupied = true;
                flight.AssignedGateId = gate.GateId;
                log($"[GATE ASSIGNED] Waiting flight {flight.FlightNumber} assigned to newly opened Gate {gate.GateId}");
            });

        // 9. DYNAMIC GATE PREEMPTION: Steal a gate reserved by a delayed EnRoute flight (>= 15m delay)
        // Runs at Priority 74 (right after Priority 75 free-gate assignment) so free gates are always used first.
        engine.Begin("PreemptGateFromDelayedEnRouteFlight")
            .Priority(74)
            .Where<Flight>("WAIT_FL", f => f.Status == "Landed" && string.IsNullOrEmpty(f.AssignedGateId))
            .And<Flight>("DELAYED_FL", (t, delayed) =>
                delayed.Status == "EnRoute" &&
                delayed.DelayMinutes >= 15 &&
                !string.IsNullOrEmpty(delayed.AssignedGateId) &&
                !ReferenceEquals  (delayed, t.Get<Flight>("WAIT_FL")))
            .And<Gate>("GT", (t, g) =>
                g.GateId == t.Get<Flight>("DELAYED_FL").AssignedGateId &&
                g.IsOperational)
            .Then(t =>
            {
                var waitingFlight = t.Get<Flight>("WAIT_FL");
                var delayedFlight = t.Get<Flight>("DELAYED_FL");
                var gate = t.Get<Gate>("GT");

                string stolenGateId = gate.GateId;

                // 1. Strip the pre-assigned gate from the delayed EnRoute flight (triggers Refresh on DELAYED_FL)
                delayedFlight.AssignedGateId = string.Empty;

                // 2. Reassign that gate to the waiting Landed flight (triggers Refresh on WAIT_FL)
                gate.IsOccupied = true;
                waitingFlight.AssignedGateId = stolenGateId;
                waitingFlight.WasPreempted = true;

                log($"[GATE PREEMPTED] {waitingFlight.FlightNumber} (Landed) took Gate {stolenGateId} from delayed {delayedFlight.FlightNumber} (EnRoute, {delayedFlight.DelayMinutes}m delay)");
            });
    }
}
