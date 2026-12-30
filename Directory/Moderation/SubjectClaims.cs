namespace Directory.Moderation;

using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

internal static class SubjectClaims
{
    internal static bool TryRead(ClaimsPrincipal user, out Guid subject) =>
        Guid.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), out subject);
}
