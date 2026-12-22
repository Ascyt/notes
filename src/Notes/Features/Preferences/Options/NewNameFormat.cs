using System.Globalization;
using System.Text;
using Notes.Features.Helpers;

namespace Notes.Features.Preferences.Options;

/// <summary>
/// The names of new entries (<c>newFileName</c>, <c>newDirectoryName</c>, docs/preferences/listing.md): a text with placeholders for the time
/// the entry is made (<c>{yyyy}</c>, …), and <c>{{</c> and <c>}}</c> for a brace.
/// </summary>
public static class NewNameFormat
{
    private static readonly Dictionary<string, string> Placeholders = new(StringComparer.Ordinal)
    {
        ["yyyy"] = "yyyy", ["yy"] = "yy", ["MM"] = "MM", ["dd"] = "dd", ["HH"] = "HH", ["mm"] = "mm", ["ss"] = "ss"
    };

    /// <summary>A time to check a format with: the placeholders are replaced with digits only, so the time doesn't matter.</summary>
    private static readonly DateTimeOffset SampleTime = new(2026, 12, 31, 23, 59, 59, TimeSpan.Zero);

    /// <summary>
    /// The name the format gives at the time, or null if the format isn't one (an unknown placeholder, a brace that is alone). The name is not
    /// checked here: see <see cref="IsValid"/>.
    /// </summary>
    public static string? Apply(string format, DateTimeOffset time)
    {
        StringBuilder name = new();
        for (int i = 0; i < format.Length; i++)
        {
            char c = format[i];
            // A doubled brace is the brace itself
            if (c is '{' or '}' && i + 1 < format.Length && format[i + 1] == c)
            {
                name.Append(c);
                i++;
                continue;
            }

            if (c == '}')
                return null;
            if (c != '{')
            {
                name.Append(c);
                continue;
            }

            // A placeholder, up to its closing brace
            int end = format.IndexOf('}', i + 1);
            if (end < 0 || !Placeholders.TryGetValue(format[(i + 1)..end], out string? pattern))
                return null;
            name.Append(time.ToString(pattern, CultureInfo.InvariantCulture));
            i = end;
        }

        return name.ToString();
    }

    /// <summary>
    /// Whether the format is one, and the name it gives is one a new entry may have (<see cref="NewNames.Check"/>, which also turns it into
    /// Unicode's composed form when it is used).
    /// </summary>
    public static bool IsValid(string format)
        => Apply(format, SampleTime) is { } name && NewNames.Check(name, out _) is null;
}
