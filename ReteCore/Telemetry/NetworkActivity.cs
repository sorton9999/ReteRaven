namespace ReteCore.Telemetry
{
    /// <summary>
    /// Static access point (ambient context) used by nodes to report activity.
    /// It is a thin accessor in front of <see cref="INetworkActivitySink"/>; no logic lives here beyond
    /// the enabled check, so it can later be replaced by an injected sink without touching sinks or consumers.
    /// </summary>
    public static class NetworkActivity
    {
        private static volatile INetworkActivitySink _sink = NullActivitySink.Instance;
        private static volatile bool _enabled;
        private static long _sequence;
        [ThreadStatic]
        private static Guid _cause;

        /// <summary>Restores the previous cause when disposed.</summary>
        public readonly struct CauseScope : IDisposable
        {
            private readonly Guid _previous;
            private readonly bool _active;

            internal CauseScope(Guid previous, bool active)
            {
                _previous = previous;
                _active = active;
            }

            /// <summary>Restores the previous cause.</summary>
            public void Dispose()
            {
                if (_active) _cause = _previous;
            }
        }

        /// <summary>
        /// Marks <paramref name="fact"/> as the cause of every event published on this thread until the scope is disposed.
        /// Does nothing when reporting is disabled.
        /// </summary>
        /// <param name="fact">The fact being propagated from the root.</param>
        public static CauseScope BeginCause(object fact)
        {
            if (!_enabled || fact == null)
            {
                return default;
            }

            var previous = _cause;
            _cause = CorrelationTracker.GetOrAssign(fact);
            return new CauseScope(previous, true);
        }

        /// <summary>
        /// Gets whether a sink is installed. Nodes check this before building any event so the
        /// disabled cost is a single volatile read.
        /// </summary>
        public static bool Enabled => _enabled;

        /// <summary>
        /// Gets or sets the active sink. Setting null (or <see cref="NullActivitySink.Instance"/>) disables reporting.
        /// </summary>
        public static INetworkActivitySink Sink
        {
            get => _sink;
            set
            {
                _sink = value ?? NullActivitySink.Instance;
                _enabled = !ReferenceEquals(_sink, NullActivitySink.Instance);
            }
        }

        /// <summary>
        /// Gives <paramref name="derived"/> the correlation id of <paramref name="origin"/> without publishing an event.
        /// Used when a node creates a new token from an incoming fact or token.
        /// </summary>
        /// <param name="origin">The object the new item was derived from.</param>
        /// <param name="derived">The newly created fact or token.</param>
        public static void Link(object origin, object derived)
        {
            if (_enabled)
            {
                CorrelationTracker.Propagate(origin, derived);
            }
        }

        /// <summary>
        /// Reports an activity step. The correlation id is taken from <paramref name="payload"/>
        /// (assigned on first sight), or inherited from <paramref name="origin"/> when given.
        /// </summary>
        /// <param name="kind">What happened.</param>
        /// <param name="node">The node where it happened.</param>
        /// <param name="payload">The fact or token involved.</param>
        /// <param name="origin">Optional object the payload was derived from, whose correlation id is inherited.</param>
        public static void Publish(NetworkActivityKind kind, IReteNode node, object? payload, object? origin = null)
        {
            if (!_enabled)
            {
                return;
            }

            Guid id;
            if (payload == null)
            {
                id = Guid.Empty;
            }
            else if (origin != null)
            {
                id = CorrelationTracker.Propagate(origin, payload);
            }
            else
            {
                id = CorrelationTracker.GetOrAssign(payload);
            }

            var causedBy = _cause == id ? Guid.Empty : _cause;
            _sink.OnActivity(new NetworkActivityEvent(kind, node, id, payload, DateTimeOffset.UtcNow, Interlocked.Increment(ref _sequence), causedBy));
        }
    }
}
