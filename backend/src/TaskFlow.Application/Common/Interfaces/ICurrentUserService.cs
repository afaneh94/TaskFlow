namespace TaskFlow.Application.Common.Interfaces;

/// <summary>Provides the identity of the authenticated caller.</summary>
public interface ICurrentUserService
{
    /// <summary>Id of the authenticated user. Throws if the request is anonymous.</summary>
    int UserId { get; }
}
