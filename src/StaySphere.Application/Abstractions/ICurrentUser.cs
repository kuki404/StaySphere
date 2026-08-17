namespace StaySphere.Application.Abstractions;

/// <summary>Reads the authenticated caller's identity from the validated JWT — stop re-parsing claims in every endpoint.</summary>
public interface ICurrentUser
{
    Guid Id { get; }
    string? Email { get; }
}
