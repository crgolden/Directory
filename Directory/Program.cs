using System.Data.Common;
using System.Diagnostics;
using System.Security.Claims;
using Azure.Identity;
using Directory;
using Directory.Admin;
using Directory.Campuses;
using Directory.Church;
using Directory.Crawling;
using Directory.Denomination;
using Directory.Logging;
using Directory.Messaging;
using Directory.Ministries;
using Directory.Moderation;
using Directory.Schedules;
using Directory.Search;
using Directory.User;
using Elastic.Ingest.Elasticsearch;
using Elastic.Ingest.Elasticsearch.DataStreams;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Azure;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using OpenTelemetry.Instrumentation.AspNetCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Shared.Extensions;

Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);
    var oidcAuthority = builder.Configuration.GetRequired<Uri>(SettingKeys.OidcAuthority);
    var sqlConnectionStringBuilder = builder.Configuration.GetRequiredSection(nameof(SqlConnectionStringBuilder)).Get<SqlConnectionStringBuilder>() ?? throw new InvalidOperationException($"Invalid '{nameof(SqlConnectionStringBuilder)}' section.");
    if (builder.Environment.IsProduction())
    {
        var defaultAzureCredentialOptions = builder.Configuration.GetRequiredSection(nameof(DefaultAzureCredentialOptions)).Get<DefaultAzureCredentialOptions>() ?? throw new InvalidOperationException($"Invalid '{nameof(DefaultAzureCredentialOptions)}' section.");
        var tokenCredential = new DefaultAzureCredential(defaultAzureCredentialOptions);
        Uri blobUri = builder.Configuration.GetRequired<Uri>(SettingKeys.BlobUri),
            dataProtectionKeyIdentifier = builder.Configuration.GetRequired<Uri>(SettingKeys.DataProtectionKeyIdentifier),
            elasticsearchNode = builder.Configuration.GetRequired<Uri>(SettingKeys.ElasticsearchNode);
        string applicationName = builder.Configuration.GetRequired<string>(SettingKeys.WebsiteSiteName),
            serviceBusNamespace = builder.Configuration.GetRequired<string>(SettingKeys.ServiceBusNamespace);
        builder.Services.Configure<AspNetCoreTraceInstrumentationOptions>(options => options.Filter = context => !context.Request.Path.StartsWithSegments(HostingConstants.HealthRoute, StringComparison.OrdinalIgnoreCase));
        builder.Logging.AddOpenTelemetry(openTelemetryLoggerOptions =>
        {
            openTelemetryLoggerOptions.IncludeFormattedMessage = true;
            openTelemetryLoggerOptions.IncludeScopes = true;
        });
        var elasticsearchUsername = builder.Configuration.GetRequired<string>(SettingKeys.ElasticsearchUsername);
        var elasticsearchPassword = builder.Configuration.GetRequired<string>(SettingKeys.ElasticsearchPassword);
        builder.Services
            .AddSerilog((serviceProvider, loggerConfiguration) => loggerConfiguration
                .ReadFrom.Configuration(builder.Configuration)
                .ReadFrom.Services(serviceProvider)
                .Enrich.WithProperty(nameof(IHostEnvironment.ApplicationName), applicationName)
                .WriteTo.Elasticsearch(
                    [elasticsearchNode],
                    elasticsearchSinkOptions =>
                    {
                        elasticsearchSinkOptions.DataStream = new DataStreamName(HostingConstants.LogDataStreamType, HostingConstants.LogDataStreamDataset, nameof(Directory));
                        elasticsearchSinkOptions.BootstrapMethod = BootstrapMethod.Failure;
                        elasticsearchSinkOptions.TextFormatting.MapCustom = (ecsDocument, _) =>
                        {
                            ecsDocument.Service ??= new Elastic.CommonSchema.Service();
                            ecsDocument.Service.Name = applicationName;
                            return ecsDocument;
                        };
                    },
                    transportConfiguration =>
                    {
                        var header = new BasicAuthentication(elasticsearchUsername, elasticsearchPassword);
                        transportConfiguration.Authentication(header);
                    }))
            .AddOpenTelemetry()
            .ConfigureResource(resourceBuilder => resourceBuilder
                .AddService(applicationName, null, typeof(Program).Assembly.GetName().Version?.ToString() ?? HostingConstants.UnversionedAssembly)
                .AddAttributes(new Dictionary<string, object>
                {
                    [HostingConstants.DeploymentEnvironmentAttribute] = builder.Environment.EnvironmentName.ToLowerInvariant()
                }))
            .WithMetrics(meterProviderBuilder => meterProviderBuilder
                .AddMeter(HostingConstants.HostingMeterName)
                .AddRuntimeInstrumentation()
                .AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration.GetRequired<string>(SettingKeys.AlloyEndpoint))))
            .WithTracing(tracerProviderBuilder => tracerProviderBuilder
                .SetSampler(new AlwaysOnSampler())
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddSqlClientInstrumentation()
                .AddOtlpExporter(o => o.Endpoint = new Uri(builder.Configuration.GetRequired<string>(SettingKeys.AlloyEndpoint))))
            .Services
            .AddDataProtection()
            .SetApplicationName(applicationName)
            .PersistKeysToAzureBlobStorage(blobUri, tokenCredential)
            .ProtectKeysWithAzureKeyVault(dataProtectionKeyIdentifier, tokenCredential).Services
            .AddAzureClients(azureClientFactoryBuilder =>
            {
                azureClientFactoryBuilder.UseCredential(tokenCredential);
                azureClientFactoryBuilder.AddServiceBusClientWithNamespace(serviceBusNamespace).WithName(ServiceBusNames.Client);
            });
    }
    else
    {
        var serviceBusConnectionString = builder.Configuration.GetRequired<string>(SettingKeys.ServiceBusConnectionString);
        builder.Services
            .AddSerilog((serviceProvider, loggerConfiguration) => loggerConfiguration
                .ReadFrom.Configuration(builder.Configuration)
                .ReadFrom.Services(serviceProvider))
            .AddDataProtection()
            .UseEphemeralDataProtectionProvider().Services
            .AddAzureClients(azureClientFactoryBuilder =>
            {
                azureClientFactoryBuilder.AddServiceBusClient(serviceBusConnectionString).WithName(ServiceBusNames.Client);
            });
    }

    builder.Services.ConfigureHttpJsonOptions(jsonOptions =>
        jsonOptions.SerializerOptions.Converters.Add(new OptionalConverterFactory()));

    builder.Services.AddScoped<DbConnection>(_ =>
    {
        var conn = SqlClientFactory.Instance.CreateConnection() ?? throw new InvalidOperationException($"{nameof(SqlClientFactory)} failed to create a {nameof(DbConnection)}.");
        conn.ConnectionString = sqlConnectionStringBuilder.ConnectionString;
        return conn;
    });
    builder.Services
        .AddAuthentication()
        .AddJwtBearer(jwtBearerOptions =>
        {
            jwtBearerOptions.Authority = oidcAuthority.ToString();
            jwtBearerOptions.TokenValidationParameters.ValidateAudience = false;
            jwtBearerOptions.MapInboundClaims = false;
        }).Services
        .AddAuthorizationBuilder()
        .AddPolicy(AuthorizationPolicies.DirectoryPolicy, policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.RequireClaim(OpenIdConnectParameterNames.Scope, AuthorizationPolicies.DirectoryScope);
        })
        .AddPolicy(AuthorizationPolicies.ChurchesModPolicy, policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.RequireAssertion(context => AuthorizationPolicies.GrantsChurchesMod(context.User));
        });
    builder.Services
        .AddSingleton<IAuthorizationMiddlewareResultHandler, AccessDecisionTrace>()
        .AddScoped<AdminService>()
        .AddScoped<ChurchService>()
        .AddScoped<SearchService>()
        .AddScoped<CrawlingService>()
        .AddScoped<ModerationService>()
        .AddScoped<DenominationService>()
        .AddScoped<ScheduleService>()
        .AddScoped<MinistryService>()
        .AddScoped<CampusService>()
        .AddOpenApi()
        .AddHealthChecks().Services
        .Configure<ForwardedHeadersOptions>(forwardedHeadersOptions =>
        {
            forwardedHeadersOptions.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            forwardedHeadersOptions.KnownIPNetworks.Clear();
            forwardedHeadersOptions.KnownProxies.Clear();
        });

    var app = builder.Build();
    app.UseForwardedHeaders();
    app.UseSerilogRequestLogging(options =>
    {
        options.GetLevel = RequestLogLevel.Of;
        options.EnrichDiagnosticContext = (diagnosticContext, _) =>
        {
            if (Activity.Current is null)
            {
                return;
            }

            diagnosticContext.Set(nameof(Activity.TraceId), Activity.Current.TraceId.ToString());
            diagnosticContext.Set(nameof(Activity.SpanId), Activity.Current.SpanId.ToString());
        };
    });
    if (app.Environment.IsDevelopment())
    {
        app.UseDeveloperExceptionPage();
    }
    else
    {
        app.UseHsts();
    }

    app.UseHttpsRedirection().UseAuthentication();
    app.Use((ctx, next) =>
    {
        CallerTrace.Tag(Activity.Current, ctx.User);
        return next(ctx);
    });
    app.UseAuthorization();
    app.Use((ctx, next) =>
    {
        if (ctx.User.Identity?.IsAuthenticated != true)
        {
            return next(ctx);
        }

        using (Serilog.Context.LogContext.PushProperty(HostingConstants.UserIdLogProperty, ctx.User.FindFirstValue(JwtRegisteredClaimNames.Sub)))
        using (Serilog.Context.LogContext.PushProperty(HostingConstants.UserEmailLogProperty, ctx.User.FindFirstValue(JwtRegisteredClaimNames.Email)))
        {
            return next(ctx);
        }
    });
    app.MapOpenApi();
    app.MapHealthChecks(HostingConstants.HealthRoute).DisableHttpMetrics();
    app.MapAdminEndpoints();
    app.MapChurchEndpoints();
    app.MapSearchEndpoints();
    app.MapDenominationEndpoints();
    app.MapCrawlingEndpoints();
    app.MapModerationEndpoints();
    app.MapUserEndpoints();
    app.MapScheduleEndpoints();
    app.MapMinistryEndpoints();
    app.MapCampusEndpoints();
    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, HostingConstants.TerminatedUnexpectedly);
}
finally
{
    await Log.CloseAndFlushAsync();
}
