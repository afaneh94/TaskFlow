namespace TaskFlow.Application.Common.Exceptions;

/// <summary>Base type for expected, client-facing errors. Mapped to ProblemDetails by the API.</summary>
public abstract class AppException(string message) : Exception(message);

/// <summary>The resource does not exist, or the caller is not allowed to know that it exists.</summary>
public sealed class NotFoundException(string message) : AppException(message)
{
    public NotFoundException(string resource, object key) : this($"{resource} '{key}' was not found.") { }
}

/// <summary>The caller can see the resource but is not allowed to perform the action.</summary>
public sealed class ForbiddenException(string message) : AppException(message);

/// <summary>The request conflicts with the current state (e.g. duplicate email).</summary>
public sealed class ConflictException(string message) : AppException(message);

/// <summary>Authentication failed (bad credentials).</summary>
public sealed class UnauthorizedException(string message) : AppException(message);
