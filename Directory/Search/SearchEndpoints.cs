namespace Directory.Search;

using System.Diagnostics.CodeAnalysis;
using Directory.Church;

[ExcludeFromCodeCoverage]
public static class SearchEndpoints
{
    public const string Route = "/search";

    private const string Tag = "Search";

    public static IEndpointRouteBuilder MapSearchEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(Route, async (
            [AsParameters] SearchRequest request,
            SearchService service,
            CancellationToken ct) =>
        {
            var page = Math.Max(1, request.Page);
            var pageSize = Math.Clamp(request.PageSize, PageSizeBounds.Smallest, PageSizeBounds.Largest);
            var query = new SearchQuery(
                request.Q,
                request.Lat,
                request.Lng,
                request.RadiusMiles,
                request.State,
                request.DenominationId,
                request.WorshipStyle,
                request.WheelchairAccessible,
                request.DayOfWeek,
                request.StartTimeBefore,
                request.StartTimeAfter,
                page,
                pageSize,
                request.Sort);
            if (SearchService.DescribeInvalidQuery(query) is { } invalid)
            {
                return Results.BadRequest(invalid);
            }

            var (items, totalCount) = await service.SearchAsync(query, ct);
            return Results.Ok(new SearchPagedResult(items, totalCount, page, pageSize));
        }).WithTags(Tag);

        return app;
    }
}
