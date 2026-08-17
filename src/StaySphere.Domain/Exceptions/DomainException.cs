namespace StaySphere.Domain.Exceptions;

/// <summary>
/// Thrown when an entity method is asked to make a state transition or mutation that violates a
/// domain invariant (e.g. checking in a reservation that was never confirmed, refunding more than
/// was captured). Application-layer services catch this and turn it into a
/// <c>Result&lt;T&gt;.Failure</c> — it never escapes to an HTTP response as a raw exception.
/// </summary>
public sealed class DomainException(string message) : Exception(message);
