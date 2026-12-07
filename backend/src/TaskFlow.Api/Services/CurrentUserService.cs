using System.IdentityModel.Tokens.Jwt;
using TaskFlow.Application.Common.Interfaces;

namespace TaskFlow.Api.Services;

/// <summary>Reads the authenticated user's id from the JWT "sub" claim.</summary>
public sealed class CurrentUserService(IHttpContextAccessor httpContextAccessor) : ICurrentUserService
{
    public int UserId
    {
        get
        {
            var sub = httpContextAccessor.HttpContext?.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
            return int.TryParse(sub, out var id)
                ? id
                : throw new UnauthorizedAccessException("The request is not authenticated.");
        }
    }
}
