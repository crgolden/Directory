namespace Directory.Logging;

using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

internal sealed class AccessDecisionTrace : IAuthorizationMiddlewareResultHandler
{
    internal const string OutcomeTagName = "authorization.outcome";

    internal const string PolicyTagName = "authorization.policy";

    internal const string FailedRequirementsTagName = "authorization.failed_requirements";

    internal const string AllowedOutcome = "allowed";

    internal const string SignInNeededOutcome = "sign_in_needed";

    internal const string ForbiddenOutcome = "forbidden";

    private readonly AuthorizationMiddlewareResultHandler _inner = new();

    public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        var policies = context.GetEndpoint()?.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(x => x.Policy).OfType<string>() ?? [];
        var failed = authorizeResult.AuthorizationFailure?.FailedRequirements.Select(x => x.ToString()).OfType<string>() ?? [];
        Activity.Current
            ?.SetTag(OutcomeTagName, OutcomeOf(authorizeResult))
            .SetTag(PolicyTagName, policies.ToArray())
            .SetTag(FailedRequirementsTagName, failed.ToArray());
        return _inner.HandleAsync(next, context, policy, authorizeResult);
    }

    private static string OutcomeOf(PolicyAuthorizationResult result)
    {
        if (result.Succeeded)
        {
            return AllowedOutcome;
        }

        return result.Forbidden ? ForbiddenOutcome : SignInNeededOutcome;
    }
}
