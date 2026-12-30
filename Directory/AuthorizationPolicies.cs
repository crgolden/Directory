namespace Directory;

using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

internal static class AuthorizationPolicies
{
    internal const string DirectoryPolicy = "Directory";

    internal const string ChurchesModPolicy = "ChurchesMod";

    internal const string DirectoryScope = "directory";

    internal const string ChurchesModClaimType = "churches.mod";

    internal const string ChurchesModClaimValue = "true";

    internal static bool GrantsChurchesMod(ClaimsPrincipal user) =>
        user.HasClaim(OpenIdConnectParameterNames.Scope, DirectoryScope)
        && user.HasClaim(claim => string.Equals(claim.Type, JwtRegisteredClaimNames.Sub, StringComparison.Ordinal))
        && user.HasClaim(ChurchesModClaimType, ChurchesModClaimValue);
}
