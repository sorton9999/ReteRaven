using ReteCore;
using System.Security.Cryptography;
using System.Text;

namespace AirportOperationsSim.Models;

public class Terminal : Fact
{
    private string _terminalName = string.Empty;
    public string TerminalName
    {
        get => _terminalName;
        set => SetField(ref _terminalName, value, nameof(TerminalName));
    }

    private int _maxCapacity;
    public int MaxCapacity
    {
        get => _maxCapacity;
        set => SetField(ref _maxCapacity, value, nameof(MaxCapacity));
    }

    public override string ToString() => $"[ID:{Id}, Val:{TerminalName} Max={MaxCapacity}]";

    public override IFact Snapshot() => new Terminal
    {
        Id = Id,
        TerminalName = TerminalName,
        MaxCapacity = MaxCapacity
    };
}

public class Gate : Fact
{
    private string _gateId = string.Empty;
    public string GateId
    {
        get => _gateId;
        set => SetField(ref _gateId, value, nameof(GateId));
    }

    private string _terminalName = string.Empty;
    public string TerminalName
    {
        get => _terminalName;
        set => SetField(ref _terminalName, value, nameof(TerminalName));
    }

    private bool _isOccupied;
    public bool IsOccupied
    {
        get => _isOccupied;
        set => SetField(ref _isOccupied, value, nameof(IsOccupied));
    }

    private bool _isOperational = true;
    public bool IsOperational
    {
        get => _isOperational;
        set => SetField(ref _isOperational, value, nameof(IsOperational));
    }

    public override string ToString() => $"[ID:{Id}, Val:{GateId}@{TerminalName} Occupied={IsOccupied} Operational={IsOperational}]";

    public override IFact Snapshot() => new Gate
    {
        Id = Id,
        GateId = GateId,
        TerminalName = TerminalName,
        IsOccupied = IsOccupied,
        IsOperational = IsOperational
    };
}

public class Flight : Fact
{
    private string _flightNumber = string.Empty;
    public string FlightNumber
    {
        get => _flightNumber;
        set => SetField(ref _flightNumber, value, nameof(FlightNumber));
    }

    private string _airline = string.Empty;
    public string Airline
    {
        get => _airline;
        set => SetField(ref _airline, value, nameof(Airline));
    }

    private string _assignedGateId = string.Empty;
    public string AssignedGateId
    {
        get => _assignedGateId;
        set => SetField(ref _assignedGateId, value, nameof(AssignedGateId));
    }

    private string _status = "EnRoute";
    public string Status
    {
        get => _status;
        set => SetField(ref _status, value, nameof(Status));
    }

    private int _passengerCount;
    public int PassengerCount
    {
        get => _passengerCount;
        set => SetField(ref _passengerCount, value, nameof(PassengerCount));
    }

    private int _delayMinutes;
    public int DelayMinutes
    {
        get => _delayMinutes;
        set => SetField(ref _delayMinutes, value, nameof(DelayMinutes));
    }

    private bool _wasPreempted;
    public bool WasPreempted
    {
        get => _wasPreempted;
        set => SetField(ref _wasPreempted, value, nameof(WasPreempted));
    }

    public override string ToString() => $"[ID:{Id}, Val:{FlightNumber} Status={Status} Gate={AssignedGateId} Delay={DelayMinutes}m Pax={PassengerCount} Preempted={WasPreempted}]";

    public override IFact Snapshot() => new Flight
    {
        Id = Id,
        FlightNumber = FlightNumber,
        Airline = Airline,
        AssignedGateId = AssignedGateId,
        Status = Status,
        PassengerCount = PassengerCount,
        DelayMinutes = DelayMinutes,
        WasPreempted = WasPreempted
    };
}

public class GroundCrew : Fact
{
    private string _crewId = string.Empty;
    public string CrewId
    {
        get => _crewId;
        set => SetField(ref _crewId, value, nameof(CrewId));
    }

    private string _assignedTerminal = string.Empty;
    public string AssignedTerminal
    {
        get => _assignedTerminal;
        set => SetField(ref _assignedTerminal, value, nameof(AssignedTerminal));
    }

    private bool _isAvailable = true;
    public bool IsAvailable
    {
        get => _isAvailable;
        set => SetField(ref _isAvailable, value, nameof(IsAvailable));
    }

    public override string ToString() => $"[ID:{Id}, Val:{CrewId}@{AssignedTerminal} Available={IsAvailable}]";

    public override IFact Snapshot() => new GroundCrew
    {
        Id = Id,
        CrewId = CrewId,
        AssignedTerminal = AssignedTerminal,
        IsAvailable = IsAvailable
    };
}

public class WeatherCondition : Fact
{
    private string _terminalName = string.Empty;
    public string TerminalName
    {
        get => _terminalName;
        set => SetField(ref _terminalName, value, nameof(TerminalName));
    }

    private string _severity = "Clear";
    public string Severity
    {
        get => _severity;
        set => SetField(ref _severity, value, nameof(Severity));
    }

    public override string ToString() => $"[ID:{Id}, Val:{TerminalName} Severity={Severity}]";

    public override IFact Snapshot() => new WeatherCondition
    {
        Id = Id,
        TerminalName = TerminalName,
        Severity = Severity
    };
}

public class TerminalHoldDirective : Fact
{
    public string TerminalName { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;

    public static TerminalHoldDirective ForTerminal(string terminalName, string reason)
    {
        byte[] hash = MD5.HashData(Encoding.UTF8.GetBytes($"TerminalHoldDirective:{terminalName}"));
        return new TerminalHoldDirective
        {
            Id = new Guid(hash),
            TerminalName = terminalName,
            Reason = reason
        };
    }

    public override string ToString() => $"[ID:{Id}, Val:{TerminalName} Reason={Reason}]";

    public override IFact Snapshot() => new TerminalHoldDirective
    {
        Id = Id,
        TerminalName = TerminalName,
        Reason = Reason
    };
}

public class AirportStatusAlert : Fact
{
    public string TerminalName { get; set; } = string.Empty;
    public string AlertLevel { get; set; } = string.Empty;

    public static AirportStatusAlert ForTerminal(string terminalName, string alertLevel)
    {
        byte[] hash = MD5.HashData(Encoding.UTF8.GetBytes($"AirportStatusAlert:{terminalName}"));
        return new AirportStatusAlert
        {
            Id = new Guid(hash),
            TerminalName = terminalName,
            AlertLevel = alertLevel
        };
    }

    public override string ToString() => $"[ID:{Id}, Val:{TerminalName} Level={AlertLevel}]";

    public override IFact Snapshot() => new AirportStatusAlert
    {
        Id = Id,
        TerminalName = TerminalName,
        AlertLevel = AlertLevel
    };
}
