namespace ReteCore.Telemetry
{
    /// <summary>
    /// A sink that keeps only the most recent events in a fixed-size ring, used as the history for snapshots.
    /// Enqueue is O(1) and allocation-free after construction.
    /// </summary>
    public sealed class RingBufferActivitySink : INetworkActivitySink
    {
        private readonly NetworkActivityEvent?[] _ring;
        private readonly object _gate = new();
        private int _next;
        private int _count;

        /// <summary>Creates a ring that keeps the last <paramref name="capacity"/> events.</summary>
        /// <param name="capacity">Must be at least 1.</param>
        public RingBufferActivitySink(int capacity)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
            _ring = new NetworkActivityEvent?[capacity];
        }

        /// <summary>Gets the ring capacity.</summary>
        public int Capacity => _ring.Length;

        /// <inheritdoc />
        public void OnActivity(NetworkActivityEvent activity)
        {
            lock (_gate)
            {
                _ring[_next] = activity;
                _next = (_next + 1) % _ring.Length;
                if (_count < _ring.Length) _count++;
            }
        }

        /// <summary>Returns the retained events, oldest first.</summary>
        public IReadOnlyList<NetworkActivityEvent> ToList()
        {
            lock (_gate)
            {
                var list = new List<NetworkActivityEvent>(_count);
                int start = _count < _ring.Length ? 0 : _next;
                for (int i = 0; i < _count; i++)
                {
                    list.Add(_ring[(start + i) % _ring.Length]!);
                }
                return list;
            }
        }
    }
}
