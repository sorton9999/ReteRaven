using System.Reflection;

namespace ReteCore.Telemetry
{
    /// <summary>
    /// Default describer. Tokens list their bound aliases; facts list their public readable instance properties
    /// declared below <see cref="Fact"/>, via reflection. Values are read when called, so call it on a copy
    /// (see <see cref="IFact.Snapshot"/>) if the state at a specific moment matters.
    /// </summary>
    public sealed class DefaultPayloadDescriber : IActivityPayloadDescriber
    {
        private readonly int _maxText;

        /// <summary>Creates a describer.</summary>
        /// <param name="maxTextLength">Longest text kept for one value before it is cut with an ellipsis (minimum 4); 0 keeps full text. Default 300.</param>
        public DefaultPayloadDescriber(int maxTextLength = 300)
        {
            if (maxTextLength < 0 || (maxTextLength > 0 && maxTextLength < 4))
            {
                throw new ArgumentOutOfRangeException(nameof(maxTextLength), "Use 0 for no limit, or at least 4.");
            }
            _maxText = maxTextLength;
        }

        /// <summary>Shared instance.</summary>
        public static DefaultPayloadDescriber Instance { get; } = new();

        /// <inheritdoc />
        public string Summarize(object? payload)
        {
            switch (payload)
            {
                case null:
                    return "(none)";
                case Token token:
                    return "Token(" + string.Join(", ", token.NamedFacts.Select(kv => $"{kv.Key}={Short(kv.Value)}")) + ")";
                default:
                    return Short(payload);
            }
        }

        /// <inheritdoc />
        public PayloadDetail Describe(object? payload, int maxDepth = 3)
        {
            if (payload is Token token)
            {
                var children = token.NamedFacts
                    .Select(kv => DescribeFact(kv.Key, kv.Value, maxDepth - 1))
                    .ToList();
                return new PayloadDetail("Token", null, children);
            }

            return DescribeFact(payload?.GetType().Name ?? "(none)", payload, maxDepth);
        }

        private PayloadDetail DescribeFact(string name, object? fact, int depth)
        {
            if (fact == null || IsSimple(fact) || depth <= 0)
            {
                return new PayloadDetail(name, Short(fact), Array.Empty<PayloadDetail>());
            }

            var props = new List<PayloadDetail>();
            foreach (var p in fact.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length > 0 || !p.CanRead || p.DeclaringType == typeof(Fact))
                {
                    continue;
                }

                object? value;
                try { value = p.GetValue(fact); }
                catch { value = "(unreadable)"; }

                props.Add(DescribeFact(p.Name, value, depth - 1));
            }

            return new PayloadDetail(name, fact.GetType().Name, props);
        }

        private static bool IsSimple(object value) =>
            value is string || value.GetType().IsPrimitive || value.GetType().IsEnum ||
            value is decimal || value is Guid || value is DateTime || value is DateTimeOffset || value is TimeSpan;

        private string Short(object? value)
        {
            var text = value?.ToString() ?? "null";
            if (_maxText <= 0 || text.Length <= _maxText) return text;
            return text.Substring(0, _maxText - 3) + "...";
        }
    }
}
