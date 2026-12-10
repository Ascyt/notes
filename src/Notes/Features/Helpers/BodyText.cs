using System.Text;

namespace Notes.Features.Helpers;

/// <summary>The body of a request as text, for what is sent as a whole text and checked before anything is written (a configuration, preferences).</summary>
public static class BodyText
{
    /// <summary>
    /// The body as text, or null if it is longer than <paramref name="maxLength"/> characters (it stops reading there). Throws
    /// <see cref="DecoderFallbackException"/> if it isn't UTF-8: it is refused, not read with U+FFFD in place of what doesn't fit.
    /// </summary>
    public static async Task<string?> ReadAsync(Stream body, int maxLength)
    {
        using StreamReader reader = new(body, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true));
        StringBuilder text = new();
        char[] buffer = new char[8192];
        int read;
        while ((read = await reader.ReadAsync(buffer)) > 0)
        {
            _ = text.Append(buffer, 0, read);
            if (text.Length > maxLength)
                return null;
        }

        return text.ToString();
    }
}
