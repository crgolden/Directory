namespace Directory.Campuses;

using System.Diagnostics.CodeAnalysis;
using Directory.Church;
using Directory.Entities;

[ExcludeFromCodeCoverage]
public static class CampusEndpoints
{
    internal const string Route = "/campuses";

    private const string Tag = "Campuses";

    private const string RequiredFieldsMissing = "Name, City, State, and Zip are required, and State must be a USPS code.";

    public static IEndpointRouteBuilder MapCampusEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost($"{ChurchEndpoints.Route}/{{churchId:guid}}{Route}", async (
            Guid churchId,
            CampusRequest req,
            CampusService service,
            CancellationToken ct) =>
        {
            if (!IsValid(req) || !Shared.Domain.StateCodes.TryParse(req.State, out var state))
            {
                return Results.BadRequest(RequiredFieldsMissing);
            }

            var created = await service.CreateAsync(churchId, ToCampus(churchId, req, state), ct);
            return Results.Created($"{Route}/{created.Id}", created);
        }).RequireAuthorization(AuthorizationPolicies.ChurchesModPolicy).WithTags(Tag);

        app.MapPut($"{Route}/{{id:guid}}", async (
            Guid id,
            CampusRequest req,
            CampusService service,
            CancellationToken ct) =>
        {
            if (!IsValid(req) || !Shared.Domain.StateCodes.TryParse(req.State, out var state))
            {
                return Results.BadRequest(RequiredFieldsMissing);
            }

            return await service.UpdateAsync(id, ToCampus(Guid.Empty, req, state), ct)
                ? Results.NoContent()
                : Results.NotFound();
        }).RequireAuthorization(AuthorizationPolicies.ChurchesModPolicy).WithTags(Tag);

        app.MapDelete($"{Route}/{{id:guid}}", async (
            Guid id,
            CampusService service,
            CancellationToken ct) =>
            await service.DeleteAsync(id, ct) ? Results.NoContent() : Results.NotFound())
            .RequireAuthorization(AuthorizationPolicies.ChurchesModPolicy).WithTags(Tag);

        return app;
    }

    private static bool IsValid(CampusRequest req) =>
        !string.IsNullOrWhiteSpace(req.Name) && !string.IsNullOrWhiteSpace(req.City)
        && !string.IsNullOrWhiteSpace(req.State) && !string.IsNullOrWhiteSpace(req.Zip);

    private static Campus ToCampus(Guid churchId, CampusRequest req, Shared.Domain.StateCode state) => new Campus
    {
        ChurchId = churchId,
        Name = req.Name,
        Street = req.Street,
        City = req.City,
        State = state,
        Zip = req.Zip,
        Latitude = req.Latitude,
        Longitude = req.Longitude,
    };
}
