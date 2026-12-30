namespace Directory.Tests.Unit.Api;

using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

[Trait("Category", "Unit")]
public sealed class AuthorizationPoliciesTests
{
    [Fact]
    public void DirectoryScope_MatchesTheScopeIdentityIssues()
    {
        // Act
        var scope = AuthorizationPolicies.DirectoryScope;

        // Assert
        Assert.Equal("directory", scope);
    }

    [Fact]
    public void ChurchesModClaim_MatchesTheClaimIdentityIssues()
    {
        // Act
        string[] claim = [AuthorizationPolicies.ChurchesModClaimType, AuthorizationPolicies.ChurchesModClaimValue];

        // Assert
        Assert.Equal(["churches.mod", "true"], claim);
    }

    [Fact]
    public void GrantsChurchesMod_AcceptsTheClaimIdentityIssues()
    {
        // Arrange
        var user = PrincipalWith(
            new Claim(JwtRegisteredClaimNames.Sub, Generated.NewUserId().ToString()),
            new Claim(OpenIdConnectParameterNames.Scope, AuthorizationPolicies.DirectoryScope),
            new Claim(AuthorizationPolicies.ChurchesModClaimType, AuthorizationPolicies.ChurchesModClaimValue));

        // Act
        var granted = AuthorizationPolicies.GrantsChurchesMod(user);

        // Assert
        Assert.True(granted);
    }

    [Fact]
    public void GrantsChurchesMod_RefusesAUserCarryingNoClaims()
    {
        // Arrange
        var user = PrincipalWith();

        // Act
        var granted = AuthorizationPolicies.GrantsChurchesMod(user);

        // Assert
        Assert.False(granted);
    }

    [Fact]
    public void GrantsChurchesMod_RefusesTheClaimTypeCarryingAnotherValue()
    {
        // Arrange
        var user = PrincipalWith(
            new Claim(JwtRegisteredClaimNames.Sub, Generated.NewUserId().ToString()),
            new Claim(OpenIdConnectParameterNames.Scope, AuthorizationPolicies.DirectoryScope),
            new Claim(AuthorizationPolicies.ChurchesModClaimType, Generated.NewTokenOtherThan(AuthorizationPolicies.ChurchesModClaimValue)));

        // Act
        var granted = AuthorizationPolicies.GrantsChurchesMod(user);

        // Assert
        Assert.False(granted);
    }

    [Fact]
    public void GrantsChurchesMod_RefusesAnotherClaimTypeCarryingTheValue()
    {
        // Arrange
        var user = PrincipalWith(
            new Claim(JwtRegisteredClaimNames.Sub, Generated.NewUserId().ToString()),
            new Claim(OpenIdConnectParameterNames.Scope, AuthorizationPolicies.DirectoryScope),
            new Claim(Generated.NewTokenOtherThan(AuthorizationPolicies.ChurchesModClaimType), AuthorizationPolicies.ChurchesModClaimValue));

        // Act
        var granted = AuthorizationPolicies.GrantsChurchesMod(user);

        // Assert
        Assert.False(granted);
    }

    [Fact]
    public void GrantsChurchesMod_RefusesAMachineTokenThatNamesNoUser()
    {
        // Arrange
        var user = PrincipalWith(
            new Claim(OpenIdConnectParameterNames.Scope, AuthorizationPolicies.DirectoryScope),
            new Claim(AuthorizationPolicies.ChurchesModClaimType, AuthorizationPolicies.ChurchesModClaimValue));

        // Act
        var granted = AuthorizationPolicies.GrantsChurchesMod(user);

        // Assert
        Assert.False(granted);
    }

    [Fact]
    public void GrantsChurchesMod_RefusesATokenIssuedForAnotherApi()
    {
        // Arrange
        var user = PrincipalWith(
            new Claim(JwtRegisteredClaimNames.Sub, Generated.NewUserId().ToString()),
            new Claim(OpenIdConnectParameterNames.Scope, Generated.NewTokenOtherThan(AuthorizationPolicies.DirectoryScope)),
            new Claim(AuthorizationPolicies.ChurchesModClaimType, AuthorizationPolicies.ChurchesModClaimValue));

        // Act
        var granted = AuthorizationPolicies.GrantsChurchesMod(user);

        // Assert
        Assert.False(granted);
    }

    [Fact]
    public void GrantsChurchesMod_RefusesTheScopeShapeIdentityNeverIssues()
    {
        // Arrange
        var user = PrincipalWith(
            new Claim(OpenIdConnectParameterNames.Scope, AuthorizationPolicies.ChurchesModClaimType));

        // Act
        var granted = AuthorizationPolicies.GrantsChurchesMod(user);

        // Assert
        Assert.False(granted);
    }

    private static ClaimsPrincipal PrincipalWith(params Claim[] claims) =>
        new ClaimsPrincipal(new ClaimsIdentity(claims, AuthorizationPolicies.ChurchesModPolicy));
}
