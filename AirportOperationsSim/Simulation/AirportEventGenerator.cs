using AirportOperationsSim.Engine;
using AirportOperationsSim.Events;

namespace AirportOperationsSim.Simulation;

public sealed class AirportEventGenerator : IDisposable
{
    private readonly AirportCommandHandler _handler;
    private readonly Random _rng = new();
    private CancellationTokenSource? _cts;
    private int _flightSequence = 100;

    private static readonly string[] Airlines = { "AA", "UA", "DL", "SW", "B6", "AS" };
    private static readonly string[] Terminals = { "Terminal A", "Terminal B" };
    private static readonly string[] WeatherStates = { "Clear", "Clear", "Rain", "Severe" };

    public AirportEventGenerator(AirportCommandHandler handler)
    {
        _handler = handler;
    }

    public void Start(TimeSpan interval)
    {
        if (_cts != null) return;
        _cts = new CancellationTokenSource();
        _ = RunLoopAsync(interval, _cts.Token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    private async Task RunLoopAsync(TimeSpan interval, CancellationToken token)
    {
        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(token))
        {
            GenerateAndDispatchNextEvent();
        }
    }

    /// <summary>
    /// Generates one weighted random airport event and dispatches it into the command handler.
    /// </summary>
    public void GenerateAndDispatchNextEvent()
    {
        var activeFlights = _handler.GetActiveFlights().ToList();
        int roll = _rng.Next(100);

        // 40% chance: Advance an existing flight along its lifecycle (EnRoute -> Landed -> Gated -> Departed)
        if (activeFlights.Count > 0 && roll < 40)
        {
            var flight = activeFlights[_rng.Next(activeFlights.Count)];
            string nextStatus = flight.Status switch
            {
                "EnRoute" => "Landed",
                "Landed" when !string.IsNullOrEmpty(flight.AssignedGateId) => "Gated",
                "Landed" => "Landed", // Still waiting on tarmac for an open gate!
                "Gated" => "Departed",
                _ => "Departed"
            };
            int? delayDelta = _rng.Next(100) < 30 ? flight.DelayMinutes + _rng.Next(5, 25) : null;
            _handler.Execute(new FlightStatusChangedCommand(DateTimeOffset.Now, flight.FlightNumber, nextStatus, delayDelta));
            return;
        }

        // 30% chance: Spawn a new inbound flight (if below max active traffic)
        if (activeFlights.Count < 8 && roll < 70)
        {
            string flightNum = $"{Airlines[_rng.Next(Airlines.Length)]}{Interlocked.Increment(ref _flightSequence)}";
            string terminal = Terminals[_rng.Next(Terminals.Length)];
            int pax = _rng.Next(85, 240);
            int initialDelay = _rng.Next(100) < 25 ? _rng.Next(15, 45) : 0;

            _handler.Execute(new FlightSpawnedCommand(DateTimeOffset.Now, flightNum, flightNum[..2], terminal, pax, initialDelay));
            return;
        }

        // 15% chance: Weather shift on a terminal
        if (roll < 85)
        {
            string terminal = Terminals[_rng.Next(Terminals.Length)];
            string severity = WeatherStates[_rng.Next(WeatherStates.Length)];
            _handler.Execute(new WeatherChangedCommand(DateTimeOffset.Now, terminal, severity));
            return;
        }

        // 15% chance: Transient Gate Maintenance toggle
        var gates = _handler.GetGates().ToList();
        if (gates.Count > 0)
        {
            var gate = gates[_rng.Next(gates.Count)];
            bool closeGate = gate.IsOperational && !gate.IsOccupied;
            _handler.Execute(new GateMaintenanceCommand(
                DateTimeOffset.Now,
                gate.GateId,
                closeGate,
                closeGate ? "Jetbridge sensor fault" : "Maintenance signed off"));
        }
    }

    public void Dispose() => Stop();
}
