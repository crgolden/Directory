namespace Directory.Tests.Integration;

using Directory.Logging;
using Directory.Tests.Integration.TestSupport;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

[Trait("Category", "Integration")]
public sealed class AccessDecisionTests : IClassFixture<DirectoryWebApplicationFactory>
{
    private readonly DirectoryWebApplicationFactory _factory;

    public AccessDecisionTests(DirectoryWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void TheApplication_RecordsItsAccessDecisions()
    {
        var handler = _factory.Services.GetRequiredService<IAuthorizationMiddlewareResultHandler>();

        Assert.IsType<AccessDecisionTrace>(handler);
    }
}
