namespace Directory.Search;

using System.Globalization;
using System.Text;
using Directory.Church;

internal static class SearchSql
{
    private const string SelectTotalCount = "SELECT COUNT(*) AS [TotalCount]";

    private const string ThenSelectChurches = "; SELECT " + ChurchService.SelectColumns;

    private const string Distance = "[dbo].[fn_HaversineDistance](@Lat, @Lng, c.[Latitude], c.[Longitude])";

    private const string DistanceColumn = ", " + Distance + " AS [DistanceMiles]";

    private const string PageWindow = " OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY";

    private const string FromChurches = " FROM [dbo].[Churches] c";

    private const string WhereActive = " WHERE c.[IsActive] = 1";

    private const string AndState = " AND c.[State] = @State";

    private const string AndDenomination = " AND c.[DenominationId] = @DenominationId";

    private const string AndWorshipStyle = " AND c.[WorshipStyle] = @WorshipStyle";

    private const string AndWheelchairAccessible = " AND c.[WheelchairAccessible] = @WheelchairAccessible";

    private const string AndWithinRadius = " AND " + Distance + " <= @RadiusMiles";

    private const string OrderByDistance = " ORDER BY " + Distance + " ASC, c.[CanonicalName] ASC";

    private const string OrderByName = " ORDER BY c.[CanonicalName] ASC";

    private const string AndHasSchedule =
        " AND EXISTS (SELECT 1 FROM [dbo].[ServiceSchedules] ss WHERE ss.[ChurchId] = c.[Id]";

    private const string AndDayOfWeek = " AND ss.[DayOfWeek] = @DayOfWeek";

    private const string AndStartsAfter = " AND ss.[StartTime] >= @StartTimeAfter";

    private const string AndStartsBefore = " AND ss.[StartTime] <= @StartTimeBefore";

    private static readonly CompositeFormat TermJoin = CompositeFormat.Parse(
        " INNER JOIN CONTAINSTABLE([dbo].[Churches], ([CanonicalName], [City]), @Q{0}) AS ft{0} ON ft{0}.[KEY] = c.[Id]");

    internal static string BuildQuery(SearchQuery q, out bool hasDistance)
    {
        hasDistance = q is { Lat: not null, Lng: not null };
        var termCount = SearchService.BuildTermConditions(q.Q).Count;
        var scope = BuildFromAndWhere(q, termCount, hasDistance);

        var sb = new StringBuilder();
        sb.Append(SelectTotalCount);
        sb.Append(scope);
        sb.Append(ThenSelectChurches);
        if (hasDistance)
        {
            sb.Append(DistanceColumn);
        }

        sb.Append(scope);

        AppendOrderBy(sb, q, termCount, hasDistance);

        sb.Append(PageWindow);
        return sb.ToString();
    }

    private static string BuildFromAndWhere(SearchQuery q, int termCount, bool hasDistance)
    {
        var sb = new StringBuilder();
        sb.Append(FromChurches);

        for (var term = 0; term < termCount; term++)
        {
            sb.AppendFormat(CultureInfo.InvariantCulture, TermJoin, term);
        }

        sb.Append(WhereActive);

        if (!string.IsNullOrWhiteSpace(q.State))
        {
            sb.Append(AndState);
        }

        if (q.DenominationId.HasValue)
        {
            sb.Append(AndDenomination);
        }

        if (q.WorshipStyle.HasValue)
        {
            sb.Append(AndWorshipStyle);
        }

        if (q.WheelchairAccessible.HasValue)
        {
            sb.Append(AndWheelchairAccessible);
        }

        if (hasDistance)
        {
            sb.Append(AndWithinRadius);
        }

        AppendScheduleFilter(sb, q);

        return sb.ToString();
    }

    private static void AppendOrderBy(StringBuilder sb, SearchQuery q, int termCount, bool hasDistance)
    {
        switch (SearchService.ResolveSortMode(q, termCount > 0, hasDistance))
        {
            case SearchService.SortMode.Relevance:
                RelevanceOrder.Append(sb, termCount);
                break;
            case SearchService.SortMode.Distance:
                sb.Append(OrderByDistance);
                break;
            default:
                sb.Append(OrderByName);
                break;
        }
    }

    private static void AppendScheduleFilter(StringBuilder sb, SearchQuery q)
    {
        if (!q.DayOfWeek.HasValue && !q.StartTimeAfter.HasValue && !q.StartTimeBefore.HasValue)
        {
            return;
        }

        sb.Append(AndHasSchedule);
        if (q.DayOfWeek.HasValue)
        {
            sb.Append(AndDayOfWeek);
        }

        if (q.StartTimeAfter.HasValue)
        {
            sb.Append(AndStartsAfter);
        }

        if (q.StartTimeBefore.HasValue)
        {
            sb.Append(AndStartsBefore);
        }

        sb.Append(')');
    }
}
