namespace Directory.Schedules;

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Directory.Church;

[ExcludeFromCodeCoverage]
public static class ScheduleEndpoints
{
    internal const string Route = "/schedules";

    private const string Tag = "Schedules";

    private const string InvalidDayOrStartTime = "Invalid dayOfWeek or startTime.";

    public static IEndpointRouteBuilder MapScheduleEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost($"{ChurchEndpoints.Route}/{{churchId:guid}}{Route}", async (
            Guid churchId,
            ScheduleRequest req,
            ScheduleService service,
            CancellationToken ct) =>
        {
            if (!TimeOnly.TryParse(req.StartTime, CultureInfo.InvariantCulture, out var startTime) || req.DayOfWeek > ScheduleService.MaxDayOfWeek)
            {
                return Results.BadRequest(InvalidDayOrStartTime);
            }

            var created = await service.CreateAsync(churchId, req.DayOfWeek, startTime, req.Description, ct);
            return Results.Created($"{Route}/{created.Id}", created);
        }).RequireAuthorization(AuthorizationPolicies.ChurchesModPolicy).WithTags(Tag);

        app.MapPut($"{Route}/{{id:guid}}", async (
            Guid id,
            ScheduleRequest req,
            ScheduleService service,
            CancellationToken ct) =>
        {
            if (!TimeOnly.TryParse(req.StartTime, CultureInfo.InvariantCulture, out var startTime) || req.DayOfWeek > ScheduleService.MaxDayOfWeek)
            {
                return Results.BadRequest(InvalidDayOrStartTime);
            }

            return await service.UpdateAsync(id, req.DayOfWeek, startTime, req.Description, ct)
                ? Results.NoContent()
                : Results.NotFound();
        }).RequireAuthorization(AuthorizationPolicies.ChurchesModPolicy).WithTags(Tag);

        app.MapDelete($"{Route}/{{id:guid}}", async (
            Guid id,
            ScheduleService service,
            CancellationToken ct) =>
            await service.DeleteAsync(id, ct) ? Results.NoContent() : Results.NotFound())
            .RequireAuthorization(AuthorizationPolicies.ChurchesModPolicy).WithTags(Tag);

        return app;
    }
}
