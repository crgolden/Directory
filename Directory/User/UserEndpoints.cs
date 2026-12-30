namespace Directory.User;

using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

[ExcludeFromCodeCoverage]
public static class UserEndpoints
{
    private const string Route = "/me";

    private const string Tag = "User";

    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(Route, (ClaimsPrincipal user) =>
        {
            if (user.Identity?.IsAuthenticated != true)
            {
                return Results.Ok(new { IsAuthenticated = false });
            }

            return Results.Ok(new
            {
                IsAuthenticated = true,
                Sub = user.FindFirstValue(JwtRegisteredClaimNames.Sub),
                Email = user.FindFirstValue(JwtRegisteredClaimNames.Email),
                Name = user.FindFirstValue(JwtRegisteredClaimNames.Name),
            });
        }).WithTags(Tag).AllowAnonymous();

        return app;
    }
}
