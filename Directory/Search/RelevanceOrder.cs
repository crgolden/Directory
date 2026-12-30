namespace Directory.Search;

using System.Globalization;
using System.Text;

internal static class RelevanceOrder
{
    private const string OrderByNameMatch =
        " ORDER BY CASE WHEN c.[CanonicalName] = @ExactQ THEN 0 " +
        "WHEN c.[CanonicalName] LIKE @PrefixQ ESCAPE '\\' THEN 1 " +
        "ELSE 2 END ASC, ";

    private const string ThenByName = " DESC, c.[CanonicalName] ASC";

    private const string RankSeparator = " + ";

    private static readonly CompositeFormat TermRank = CompositeFormat.Parse("ft{0}.[RANK]");

    internal static void Append(StringBuilder sb, int termCount)
    {
        var ranks = Enumerable.Range(0, termCount)
            .Select(term => string.Format(CultureInfo.InvariantCulture, TermRank, term));
        sb.Append(OrderByNameMatch);
        sb.AppendJoin(RankSeparator, ranks);
        sb.Append(ThenByName);
    }
}
