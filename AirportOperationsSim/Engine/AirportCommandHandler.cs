using AirportOperationsSim.Events;
using AirportOperationsSim.Models;
using AirportOperationsSim.Rules;

namespace AirportOperationsSim.Engine;

public sealed class AirportCommandHandler
{
    private readonly ReteEngine.ReteEngine _engine;
    private readonly object _syncLock = new();

    private readonly Dictionary<string, Terminal> _terminals = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Gate> _gates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Flight> _flights = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, WeatherCondition> _weather = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, GroundCrew> _crews = new(StringComparer.OrdinalIgnoreCase);

    public event Action<string>? LogEmitted;
    public event Action? StateUpdated;

    public ReteCore.Telemetry.QueuedActivitySink? Activity => _engine.LiveActivitySink as ReteCore.Telemetry.QueuedActivitySink;

    public AirportCommandHandler(bool enableTraceLogging = false, bool enableLiveActivity = false)
    {
        _engine = new ReteEngine.ReteEngine(new ReteEngine.ReteEngineOptions
        {
            EnableConditionTraceLogging = enableTraceLogging,
            EnableLiveActivityTracking = enableLiveActivity,
            EnableSnapshots = enableLiveActivity
        });
        MasterAirportRules.RegisterAllRules(_engine, EmitLog);
        SeedStaticInfrastructure();
    }

    /// <summary>Captures a frozen copy of the network between commands (the handler lock keeps the engine idle).</summary>
    public ReteCore.Visualization.NetworkSnapshot CaptureSnapshot()
    {
        lock (_syncLock) return _engine.CaptureSnapshot();
    }

    private void SeedStaticInfrastructure()
    {
        var termA = new Terminal { TerminalName = "Terminal A", MaxCapacity = 3 };
        var termB = new Terminal { TerminalName = "Terminal B", MaxCapacity = 3 };
        _terminals[termA.TerminalName] = termA;
        _terminals[termB.TerminalName] = termB;

        var gates = new[]
        {
            new Gate { GateId = "A1", TerminalName = "Terminal A", IsOccupied = false, IsOperational = true },
            new Gate { GateId = "A2", TerminalName = "Terminal A", IsOccupied = false, IsOperational = true },
            new Gate { GateId = "A3", TerminalName = "Terminal A", IsOccupied = false, IsOperational = true },
            new Gate { GateId = "B1", TerminalName = "Terminal B", IsOccupied = false, IsOperational = true },
            new Gate { GateId = "B2", TerminalName = "Terminal B", IsOccupied = false, IsOperational = true },
            new Gate { GateId = "B3", TerminalName = "Terminal B", IsOccupied = false, IsOperational = true }
        };
        foreach (var g in gates) _gates[g.GateId] = g;

        var wxA = new WeatherCondition { TerminalName = "Terminal A", Severity = "Clear" };
        var wxB = new WeatherCondition { TerminalName = "Terminal B", Severity = "Clear" };
        _weather[wxA.TerminalName] = wxA;
        _weather[wxB.TerminalName] = wxB;

        var c1 = new GroundCrew { CrewId = "CREW-ALPHA", AssignedTerminal = "Terminal A", IsAvailable = true };
        var c2 = new GroundCrew { CrewId = "CREW-BRAVO", AssignedTerminal = "Terminal B", IsAvailable = true };
        _crews[c1.CrewId] = c1;
        _crews[c2.CrewId] = c2;

        _engine.Assert(termA, termB, wxA, wxB, c1, c2);
        foreach (var g in gates) _engine.Assert(g);
        _engine.FireAll();
    }

    public void Execute(IAirportCommand command)
    {
        lock (_syncLock)
        {
            EmitLog(command.Description);

            switch (command)
            {
                case FlightSpawnedCommand spawn:
                    HandleSpawnFlight(spawn);
                    break;

                case FlightStatusChangedCommand statusCmd:
                    HandleFlightStatusChange(statusCmd);
                    break;

                case WeatherChangedCommand wxCmd:
                    if (_weather.TryGetValue(wxCmd.TerminalName, out var wx))
                        wx.Severity = wxCmd.NewSeverity;
                    break;

                case GateMaintenanceCommand gateCmd:
                    if (_gates.TryGetValue(gateCmd.GateId, out var gate))
                        gate.IsOperational = !gateCmd.IsOutOfService;
                    break;

                case GroundCrewDispatchCommand crewCmd:
                    if (_crews.TryGetValue(crewCmd.CrewId, out var crew))
                        crew.IsAvailable = crewCmd.IsAvailable;
                    break;
            }

            _engine.FireAll();
            StateUpdated?.Invoke();
        }
    }

    private void HandleSpawnFlight(FlightSpawnedCommand spawn)
    {
        if (_flights.ContainsKey(spawn.FlightNumber)) return;

        // Pick first open operational gate in preferred terminal (or leave empty for auto-assignment rules)
        var openGate = _gates.Values.FirstOrDefault(g =>
            g.TerminalName.Equals(spawn.PreferredTerminal, StringComparison.OrdinalIgnoreCase) &&
            g.IsOperational && !g.IsOccupied);

        var flight = new Flight
        {
            FlightNumber = spawn.FlightNumber,
            Airline = spawn.Airline,
            AssignedGateId = openGate?.GateId ?? string.Empty,
            Status = "EnRoute",
            PassengerCount = spawn.PassengerCount,
            DelayMinutes = spawn.DelayMinutes
        };

        if (openGate != null) openGate.IsOccupied = true;

        _flights[flight.FlightNumber] = flight;
        _engine.Assert(flight);
    }

    private void HandleFlightStatusChange(FlightStatusChangedCommand cmd)
    {
        if (!_flights.TryGetValue(cmd.FlightNumber, out var flight)) return;

        if (cmd.UpdatedDelayMinutes.HasValue)
            flight.DelayMinutes = cmd.UpdatedDelayMinutes.Value;

        flight.Status = cmd.NewStatus;

        if (cmd.NewStatus == "Departed")
        {
            if (!string.IsNullOrEmpty(flight.AssignedGateId) &&
                _gates.TryGetValue(flight.AssignedGateId, out var gate))
            {
                gate.IsOccupied = false;
            }
            _flights.Remove(cmd.FlightNumber);
            _engine.Retract(flight);
        }
    }

    // Read-only snapshots for the upcoming Dashboard UI & Event Generator
    public IReadOnlyCollection<Flight> GetActiveFlights() { lock (_syncLock) return _flights.Values.ToList(); }
    public IReadOnlyCollection<Gate> GetGates() { lock (_syncLock) return _gates.Values.ToList(); }
    public IReadOnlyCollection<WeatherCondition> GetWeather() { lock (_syncLock) return _weather.Values.ToList(); }
    public IReadOnlyDictionary<object, int> GetStatusCounts() { lock (_syncLock) return _engine.GetGroupByCounts("FlightStatus"); }

    private void EmitLog(string message) => LogEmitted?.Invoke($"[{DateTime.Now:HH:mm:ss}] {message}");
}
