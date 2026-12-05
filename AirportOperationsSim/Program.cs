using AirportOperationsSim.Engine;
using AirportOperationsSim.Events;
using AirportOperationsSim.Simulation;
using System.Collections.Concurrent;

namespace AirportOperationsSim;

internal static class Program
{
    private static readonly ConcurrentQueue<string> _recentLogs = new();
    private const int MaxLogLines = 14;
    private static readonly object _consoleLock = new();

    private static bool _isAutoRunning = true;
    private static int _manualFlightCounter = 900;
    private static bool _gateA1Closed = false;
    private static bool _crewAlphaOffShift = false;

    public static async Task Main(string[] args)
    {
        Console.CursorVisible = false;
        Console.Clear();

        var handler = new AirportCommandHandler(enableTraceLogging: false, enableLiveActivity: true);
        using var generator = new AirportEventGenerator(handler);

        // Rudimentary live-activity consumer: stream node activity to a file.
        using var activityLog = new StreamWriter("activity.log", append: false) { AutoFlush = true };
        var activityTask = Task.Run(async () =>
        {
            await foreach (var e in handler.Activity!.ReadAllAsync())
            {
                activityLog.WriteLine($"{e.Timestamp:HH:mm:ss.fff} {e.Kind,-9} {e.Node?.GetType().Name,-22} {e.CorrelationId.ToString("N")[..8]} {e.Payload}");
            }
        });

        // Subscribe to rule and command logs from the handler
        handler.LogEmitted += message =>
        {
            _recentLogs.Enqueue(message);
            while (_recentLogs.Count > MaxLogLines)
            {
                _recentLogs.TryDequeue(out _);
            }
            RenderDashboard(handler);
        };

        // Re-render whenever working memory updates
        handler.StateUpdated += () => RenderDashboard(handler);

        // Seed 2 initial flights so the board starts active
        handler.Execute(new FlightSpawnedCommand(DateTimeOffset.Now, "AA100", "AA", "Terminal A", 165, 10));
        handler.Execute(new FlightSpawnedCommand(DateTimeOffset.Now, "DL200", "DL", "Terminal B", 142, 0));

        // Start randomized traffic & weather generator (1 event every 1.8 seconds)
        generator.Start(TimeSpan.FromMilliseconds(1800));
        RenderDashboard(handler);

        // Main pushbutton input loop
        while (true)
        {
            if (!Console.KeyAvailable)
            {
                await Task.Delay(50);
                continue;
            }

            var key = Console.ReadKey(intercept: true).Key;

            switch (key)
            {
                case ConsoleKey.D1:
                case ConsoleKey.NumPad1:
                    // Pushbutton 1: Trigger Severe Storm at Terminal A (Tests TMS Weather Ground-Stop)
                    handler.Execute(new WeatherChangedCommand(DateTimeOffset.Now, "Terminal A", "Severe"));
                    break;

                case ConsoleKey.D2:
                case ConsoleKey.NumPad2:
                    // Pushbutton 2: Clear Weather at Terminal A (Tests TMS Auto-Retraction)
                    handler.Execute(new WeatherChangedCommand(DateTimeOffset.Now, "Terminal A", "Clear"));
                    break;

                case ConsoleKey.D3:
                case ConsoleKey.NumPad3:
                    // Pushbutton 3: Spawn Surge of 3 Inbound Flights to Terminal A (Tests Capacity TMS + GroupBy)
                    for (int i = 0; i < 3; i++)
                    {
                        int num = Interlocked.Increment(ref _manualFlightCounter);
                        handler.Execute(new FlightSpawnedCommand(
                            DateTimeOffset.Now, $"UA{num}", "UA", "Terminal A", 180, 15));
                    }
                    break;

                case ConsoleKey.D4:
                case ConsoleKey.NumPad4:
                    // Pushbutton 4: Toggle Gate A1 Maintenance (Tests Join + NotNode Approach Clearance)
                    _gateA1Closed = !_gateA1Closed;
                    handler.Execute(new GateMaintenanceCommand(
                        DateTimeOffset.Now,
                        "A1",
                        _gateA1Closed,
                        _gateA1Closed ? "Manual emergency inspection" : "Cleared by maintenance"));
                    break;

                case ConsoleKey.D5:
                case ConsoleKey.NumPad5:
                    // Pushbutton 5: Toggle Ground Crew Alpha Shift (Tests UnattendedLandedFlightAlert .Not rule)
                    _crewAlphaOffShift = !_crewAlphaOffShift;
                    handler.Execute(new GroundCrewDispatchCommand(
                        DateTimeOffset.Now,
                        "CREW-ALPHA",
                        "Terminal A",
                        !_crewAlphaOffShift));
                    break;

                case ConsoleKey.D6:
                case ConsoleKey.NumPad6:
                    // Pushbutton 6: Inject 45-min Delay Spike on First Active Flight (Tests GroupBy + Having + Max)
                    var target = handler.GetActiveFlights().FirstOrDefault();
                    if (target != null)
                    {
                        handler.Execute(new FlightStatusChangedCommand(
                            DateTimeOffset.Now, target.FlightNumber, target.Status, UpdatedDelayMinutes: 45));
                    }
                    break;

                case ConsoleKey.D7:
                case ConsoleKey.NumPad7:
                    // Pushbutton 7: Force Gate Preemption Scenario
                    // 1. Pick an EnRoute flight with an assigned gate and delay it by 25m
                    var enRouteWithGate = handler.GetActiveFlights()
                        .FirstOrDefault(f => f.Status == "EnRoute" && !string.IsNullOrEmpty(f.AssignedGateId));
                    if (enRouteWithGate != null)
                    {
                        handler.Execute(new FlightStatusChangedCommand(
                            DateTimeOffset.Now, enRouteWithGate.FlightNumber, "EnRoute", UpdatedDelayMinutes: 25));
                    }

                    // 2. Spawn a Landed flight with no gate (by closing/filling or spawning when full)
                    int num7 = Interlocked.Increment(ref _manualFlightCounter);
                    string preemptFlight = $"DL{num7}";
                    handler.Execute(new FlightSpawnedCommand(DateTimeOffset.Now, preemptFlight, "DL", "Terminal A", 150, 0));
                    handler.Execute(new FlightStatusChangedCommand(DateTimeOffset.Now, preemptFlight, "Landed"));
                    break;

                case ConsoleKey.P:
                    // Take a snapshot of the network and save it as JSON
                    try
                    {
                        var snapshot = handler.CaptureSnapshot();
                        string stamp = DateTime.Now.ToString("HHmmss");
                        string file = $"snapshot-{stamp}.json";
                        string htmlFile = $"snapshot-{stamp}.html";
                        ReteCore.Visualization.NetworkSnapshotJson.Save(snapshot, file);
                        File.WriteAllText(htmlFile, new ReteCore.Visualization.HtmlGraphExporter().Export(snapshot));
                        _recentLogs.Enqueue($"[SNAPSHOT] {snapshot.Graph.Nodes.Count} nodes, {snapshot.Events.Count} events -> {file}, {htmlFile}");
                    }
                    catch (Exception ex)
                    {
                        _recentLogs.Enqueue($"[SNAPSHOT] failed: {ex.Message}");
                    }
                    while (_recentLogs.Count > MaxLogLines) _recentLogs.TryDequeue(out _);
                    RenderDashboard(handler);
                    break;

                case ConsoleKey.S:
                    // Single-step one random event manually
                    generator.GenerateAndDispatchNextEvent();
                    break;

                case ConsoleKey.Spacebar:
                    // Pause / Resume background random event generator
                    _isAutoRunning = !_isAutoRunning;
                    if (_isAutoRunning)
                        generator.Start(TimeSpan.FromMilliseconds(1800));
                    else
                        generator.Stop();
                    RenderDashboard(handler);
                    break;

                case ConsoleKey.Q:
                case ConsoleKey.Escape:
                    generator.Stop();
                    Console.CursorVisible = true;
                    Console.Clear();
                    Console.WriteLine("Airport Operations Simulation terminated.");
                    return;
            }
        }
    }

    private static void RenderDashboard(AirportCommandHandler handler)
    {
        lock (_consoleLock)
        {
            Console.SetCursorPosition(0, 0);
            int width = Math.Max(80, Console.WindowWidth - 1);
            string divider = new string('=', width);
            string subDivider = new string('-', width);

            // 1. HEADER
            WriteLinePadded(divider, width);
            string modeBadge = _isAutoRunning ? "[AUTO-TRAFFIC: RUNNING]" : "[AUTO-TRAFFIC: PAUSED ]";
            WriteLinePadded($" AIRPORT OPERATIONS COMMAND CENTER (RETE ENGINE LIVE)      {modeBadge}", width);
            WriteLinePadded(divider, width);

            // 2. WEATHER & LIVE GROUPBY STATUS COUNTS
            var weatherList = handler.GetWeather();
            string wxSummary = string.Join("  |  ", weatherList.Select(w => $"{w.TerminalName}: {w.Severity.ToUpperInvariant()}"));
            WriteLinePadded($" WEATHER : {wxSummary}", width);

            var statusCounts = handler.GetStatusCounts();
            string countSummary = statusCounts.Count > 0
                ? string.Join("  |  ", statusCounts.Select(kv => $"{kv.Key}: {kv.Value}"))
                : "No active flights";
            WriteLinePadded($" COUNTS  : {countSummary}", width);
            WriteLinePadded(subDivider, width);

            // 3. GATE STATUS GRID
            var gates = handler.GetGates().OrderBy(g => g.GateId).ToList();
            string gateSummary = string.Join("  ", gates.Select(g =>
            {
                string state = !g.IsOperational ? "CLOSED" : (g.IsOccupied ? "OCCUPIED" : "OPEN");
                return $"[{g.GateId}:{state}]";
            }));
            WriteLinePadded($" GATES   : {gateSummary}", width);
            WriteLinePadded(subDivider, width);

            // 4. ACTIVE FLIGHTS TABLE (Fixed 8 rows so screen height never jumps)
            WriteLinePadded(" ACTIVE FLIGHTS:", width);
            var flights = handler.GetActiveFlights().OrderBy(f => f.FlightNumber).Take(8).ToList();
            for (int i = 0; i < 8; i++)
            {
                if (i < flights.Count)
                {
                    var f = flights[i];
                    string gate = string.IsNullOrEmpty(f.AssignedGateId) ? "NONE" : f.AssignedGateId;
                    string badge = f.WasPreempted ? " [PREEMPTED]" : "";
                    string row = $"   {f.FlightNumber,-7} | Gate: {gate,-4} | Status: {f.Status,-9} | Pax: {f.PassengerCount,3} | Delay: {f.DelayMinutes,2}m";
                    if (f.WasPreempted)
                    {
                        Console.BackgroundColor = ConsoleColor.DarkYellow;
                        Console.ForegroundColor = ConsoleColor.Black;
                    }
                    WriteLinePadded(row, width);
                    Console.ResetColor();
                }
            }

            // 5. PUSHBUTTON CONTROLS
            WriteLinePadded(subDivider, width);
            WriteLinePadded(" [1] Storm Term A  [2] Clear Term A  [3] Surge +3 Flights  [4] Toggle Gate A1 [5] Toggle Crew A", width);
            WriteLinePadded(" [6] +45m Delay    [7] Pre-Empt Gate [S] Step 1 Event [P] Snapshot [Space] Pause/Run  [Q] Quit", width);
            WriteLinePadded(divider, width);

            // 6. LIVE RETE & COMMAND LOG STREAM
            WriteLinePadded(" LIVE RETE & TMS EVENT LOG:", width);
            var logSnapshot = _recentLogs.ToArray();
            for (int i = 0; i < MaxLogLines; i++)
            {
                if (i < logSnapshot.Length)
                {
                    string line = logSnapshot[i];
                    if (line.Contains("[GATE PREEMPTED]"))
                    {
                        Console.ForegroundColor = ConsoleColor.Yellow;
                    }
                    else if (line.Contains("[TMS-"))
                    {
                        Console.ForegroundColor = ConsoleColor.Red;
                    }
                    if (line.Length > width - 2) line = line[..(width - 5)] + "...";
                    WriteLinePadded($"  {line}", width);
                    Console.ResetColor();
                }
                else
                {
                    WriteLinePadded(string.Empty, width);
                }
            }
        }
    }

    private static void WriteLinePadded(string text, int width)
    {
        if (text.Length >= width)
        {
            Console.WriteLine(text[..width]);
        }
        else
        {
            Console.WriteLine(text.PadRight(width));
        }
    }
}
