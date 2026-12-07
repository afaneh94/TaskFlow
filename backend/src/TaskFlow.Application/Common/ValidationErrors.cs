using FluentValidation;
using FluentValidation.Results;

namespace TaskFlow.Application.Common;

internal static class ValidationErrors
{
    /// <summary>Creates a validation error for a rule that needs data access and therefore lives in a service.</summary>
    public static ValidationException For(string property, string message) =>
        new([new ValidationFailure(property, message)]);
}
