namespace ReteCore.Telemetry
{
    /// <summary>
    /// The kinds of activity that can be observed while facts and tokens move through the Rete network.
    /// </summary>
    public enum NetworkActivityKind
    {
        /// <summary>A fact or token was asserted into a node.</summary>
        Assert,
        /// <summary>A fact or token was retracted from a node.</summary>
        Retract,
        /// <summary>A fact or token was refreshed in a node.</summary>
        Refresh,
        /// <summary>A join (or negation/filter) condition matched and a token was propagated.</summary>
        JoinHit,
        /// <summary>A join (or negation/filter) condition did not match and propagation stopped.</summary>
        JoinMiss,
        /// <summary>A terminal node created an activation for a rule.</summary>
        RuleFired,
        /// <summary>
        /// A queueing sink discarded events because its limits were reached. The payload is a
        /// <see cref="DroppedEventsInfo"/> and the node is null.
        /// </summary>
        Dropped
    }

    /// <summary>
    /// An immutable description of one observed step in the network. This is the only contract
    /// consumers (loggers, recorders, transports, renderers) depend on.
    /// </summary>
    /// <param name="Kind">What happened.</param>
    /// <param name="Node">The physical node where it happened. Null for <see cref="NetworkActivityKind.Dropped"/> markers.</param>
    /// <param name="CorrelationId">Identifier tying together every step caused by one originating fact.</param>
    /// <param name="Payload">The fact or token involved.</param>
    /// <param name="Timestamp">When the step was observed (UTC).</param>
    public sealed record NetworkActivityEvent(
        NetworkActivityKind Kind,
        IReteNode? Node,
        Guid CorrelationId,
        object? Payload,
        DateTimeOffset Timestamp);
}
