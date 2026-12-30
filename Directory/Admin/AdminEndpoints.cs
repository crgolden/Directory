namespace Directory.Admin;

using System.Diagnostics.CodeAnalysis;

[ExcludeFromCodeCoverage]
public static class AdminEndpoints
{
    public const string Route = "/admin";

    public const string ExportSegment = "/export";

    private const string ImportSegment = "/import";

    private const string Tag = "Admin";

    private const string CsvContentType = "text/csv";

    private const string CsvFileRequired = "A CSV file is required.";

    private static readonly HashSet<string> AllowedCsvTypes =
    [
        CsvContentType, "application/csv", "application/octet-stream",
    ];

    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(Route)
            .WithTags(Tag)
            .RequireAuthorization(AuthorizationPolicies.ChurchesModPolicy);

        group.MapPost(ImportSegment, async (
            IFormFile file,
            AdminService service,
            CancellationToken ct) =>
        {
            if (!AllowedCsvTypes.Contains(file.ContentType))
            {
                return Results.BadRequest(CsvFileRequired);
            }

            using var reader = new StreamReader(file.OpenReadStream());
            var published = await service.ImportCsvAsync(reader, ct);
            return Results.Ok(new { published });
        }).DisableAntiforgery();

        group.MapGet(ExportSegment, async (AdminService service, CancellationToken ct) =>
        {
            var csv = await service.ExportCsvAsync(ct);
            return Results.Text(csv, CsvContentType, System.Text.Encoding.UTF8);
        });

        return app;
    }
}
