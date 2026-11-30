namespace Assinafy.Sdk.Support;

internal static class HeaderValue
{
    /// <summary>
    /// Whether <paramref name="value"/> is safe to send as an HTTP header value: nonempty visible
    /// ASCII (0x21–0x7E), optionally with spaces inside but never at either end.
    /// </summary>
    internal static bool IsSafe(string value, bool allowInnerSpaces = false) =>
        value.Length > 0 &&
        value[0] != ' ' && value[^1] != ' ' &&
        value.All(character => character is >= '!' and <= '~' || allowInnerSpaces && character == ' ');
}
