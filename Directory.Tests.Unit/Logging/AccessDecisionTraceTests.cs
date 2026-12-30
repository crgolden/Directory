namespace Directory.Tests.Unit.Logging;

using System.Diagnostics;
using Directory.Logging;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;

[Trait("Category", "Unit")]
public sealed class AccessDecisionTraceTests
{
    private readonly string _policyName = Generated.NewName();

    private readonly NameAuthorizationRequirement _requirement = new(Generated.NewName());

    [Fact]
    public async Task ARefusal_NamesThePolicyAndTheRequirementThatFailed()
    {
        // Arrange
        var refused = PolicyAuthorizationResult.Forbid(AuthorizationFailure.Failed([_requirement]));

        // Act
        var (activity, reachedTheEndpoint) = await DecideAsync(NewProtectedEndpoint(), refused);

        // Assert
        Assert.Equal(AccessDecisionTrace.ForbiddenOutcome, activity.GetTagItem(AccessDecisionTrace.OutcomeTagName));
        Assert.Equal([_policyName], Assert.IsType<string[]>(activity.GetTagItem(AccessDecisionTrace.PolicyTagName)));
        Assert.Equal([_requirement.ToString()], Assert.IsType<string[]>(activity.GetTagItem(AccessDecisionTrace.FailedRequirementsTagName)));
        Assert.False(reachedTheEndpoint);
    }

    [Fact]
    public async Task ACallerWhoIsNotSignedIn_IsRecordedAsNeedingASignIn()
    {
        // Act
        var (activity, reachedTheEndpoint) = await DecideAsync(NewProtectedEndpoint(), PolicyAuthorizationResult.Challenge());

        // Assert
        Assert.Equal(AccessDecisionTrace.SignInNeededOutcome, activity.GetTagItem(AccessDecisionTrace.OutcomeTagName));
        Assert.Empty(Assert.IsType<string[]>(activity.GetTagItem(AccessDecisionTrace.FailedRequirementsTagName)));
        Assert.False(reachedTheEndpoint);
    }

    [Fact]
    public async Task AnAllowedCaller_IsRecordedAndReachesTheEndpoint()
    {
        // Act
        var (activity, reachedTheEndpoint) = await DecideAsync(NewProtectedEndpoint(), PolicyAuthorizationResult.Success());

        // Assert
        Assert.Equal(AccessDecisionTrace.AllowedOutcome, activity.GetTagItem(AccessDecisionTrace.OutcomeTagName));
        Assert.Equal([_policyName], Assert.IsType<string[]>(activity.GetTagItem(AccessDecisionTrace.PolicyTagName)));
        Assert.True(reachedTheEndpoint);
    }

    [Fact]
    public async Task ARequestWithNoEndpoint_NamesNoPolicy()
    {
        // Act
        var (activity, _) = await DecideAsync(endpoint: null, PolicyAuthorizationResult.Success());

        // Assert
        Assert.Empty(Assert.IsType<string[]>(activity.GetTagItem(AccessDecisionTrace.PolicyTagName)));
    }

    private Endpoint NewProtectedEndpoint() =>
        new(_ => Task.CompletedTask, new EndpointMetadataCollection(new AuthorizeAttribute(_policyName), new AuthorizeAttribute()), Generated.NewName());

    private async Task<(Activity Activity, bool ReachedTheEndpoint)> DecideAsync(Endpoint? endpoint, PolicyAuthorizationResult result)
    {
        await using var services = new ServiceCollection().AddSingleton(Mock.Of<IAuthenticationService>()).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.SetEndpoint(endpoint);
        var policy = new AuthorizationPolicyBuilder().AddRequirements(_requirement).Build();
        var reachedTheEndpoint = false;
        using var activity = new Activity(Generated.NewName()).Start();

        await new AccessDecisionTrace().HandleAsync(
            _ =>
            {
                reachedTheEndpoint = true;
                return Task.CompletedTask;
            },
            context,
            policy,
            result);

        return (activity, reachedTheEndpoint);
    }
}
