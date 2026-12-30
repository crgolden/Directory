namespace Directory.Church;

internal static class ChurchSql
{
    internal const string ActiveCountById =
        "SELECT COUNT(1) FROM [dbo].[Churches] WHERE [Id] = @Id AND [IsActive] = 1";

    internal const string CountBySlug = "SELECT COUNT(1) FROM [dbo].[Churches] WHERE [Slug] = @Slug";

    internal const string ActivePage =
        "SELECT COUNT(*) AS [TotalCount]" + FromActiveChurches +
        "; SELECT " + ChurchService.SelectColumns + FromActiveChurches +
        " ORDER BY c.[CanonicalName] ASC" +
        " OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY";

    private const string FromActiveChurches =
        " FROM [dbo].[Churches] c" +
        " WHERE c.[IsActive] = 1";
}
