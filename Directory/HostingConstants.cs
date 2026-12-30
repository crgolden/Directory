namespace Directory;

internal static class HostingConstants
{
    internal const string HealthRoute = "/health";

    internal const string LogDataStreamType = "logs";

    internal const string LogDataStreamDataset = "app";

    internal const string UnversionedAssembly = "0.0.0";

    internal const string DeploymentEnvironmentAttribute = "deployment.environment";

    internal const string HostingMeterName = "Microsoft.AspNetCore.Hosting";

    internal const string UserIdLogProperty = "UserId";

    internal const string UserEmailLogProperty = "UserEmail";

    internal const string TerminatedUnexpectedly = "Application terminated unexpectedly";
}
