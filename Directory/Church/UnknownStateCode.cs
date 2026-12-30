namespace Directory.Church;

using System.Globalization;

internal static class UnknownStateCode
{
    private const string Message = "Unknown state code '{0}'.";

    internal static string Describe(string? code) => string.Format(CultureInfo.InvariantCulture, Message, code);
}
