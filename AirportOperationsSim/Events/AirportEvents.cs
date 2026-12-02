namespace AirportOperationsSim.Events;

public interface IAirportCommand
{
    DateTimeOffset Timestamp { get; }
    string Description { get; }
}

// 1. Flight Traffic Lifecycle Commands
public sealed record FlightSpawnedCommand(
    DateTimeOffset Timestamp,
    string FlightNumber,
    string Airline,
    string PreferredTerminal,
    int PassengerCount,
    int DelayMinutes) : IAirportCommand
{
    public string Description => $"[TRAFFIC] New inbound flight {FlightNumber} ({Airline}, {PassengerCount} pax) requesting {PreferredTerminal}";
}

public sealed record FlightStatusChangedCommand(
    DateTimeOffset Timestamp,
    string FlightNumber,
    string NewStatus,
    int? UpdatedDelayMinutes = null) : IAirportCommand
{
    public string Description => $"[FLIGHT] {FlightNumber} transitioned to '{NewStatus}'" +
        (UpdatedDelayMinutes.HasValue ? $" (Delay: {UpdatedDelayMinutes}m)" : "");
}

// 2. Weather & Transient Incident Commands
public sealed record WeatherChangedCommand(
    DateTimeOffset Timestamp,
    string TerminalName,
    string NewSeverity) : IAirportCommand
{
    public string Description => $"[WEATHER] {TerminalName} weather updated to '{NewSeverity}'";
}

public sealed record GateMaintenanceCommand(
    DateTimeOffset Timestamp,
    string GateId,
    bool IsOutOfService,
    string Reason) : IAirportCommand
{
    public string Description => IsOutOfService
        ? $"[INCIDENT] Gate {GateId} CLOSED for maintenance ({Reason})"
        : $"[INCIDENT] Gate {GateId} REOPENED and cleared for operations";
}

public sealed record GroundCrewDispatchCommand(
    DateTimeOffset Timestamp,
    string CrewId,
    string TerminalName,
    bool IsAvailable) : IAirportCommand
{
    public string Description => IsAvailable
        ? $"[CREW] Ground crew {CrewId} checked in at {TerminalName}"
        : $"[CREW] Ground crew {CrewId} went off-shift at {TerminalName}";
}
