namespace Directory.Church;

using System.Globalization;
using System.Text;

internal static class UnknownStateCode
{
    private static readonly CompositeFormat Message = CompositeFormat.Parse("Unknown state code '{0}'.");

    internal static string Describe(string? code) => string.Format(CultureInfo.InvariantCulture, Message, code);
}
