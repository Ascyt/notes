using System.Text.RegularExpressions;

namespace Notes.Features.Redirects;

/// <summary>Puts the query of an address and those of the redirects in it together, and escapes where they lead (docs/preferences/redirects.md).</summary>
public static partial class RedirectAddresses
{
    /// <summary>
    /// Both queries (each from its "?" on, or ""), as they were written (<c>?edit</c> stays without a "="): where both have a parameter, ignoring
    /// case, only that of <paramref name="winning"/>.
    /// </summary>
    public static string Merge(string query, string winning)
    {
        string[] winningParts = PartsOf(winning);
        HashSet<string> taken = new(winningParts.Select(NameOf), StringComparer.OrdinalIgnoreCase);
        string[] parts = [.. PartsOf(query).Where(part => !taken.Contains(NameOf(part))), .. winningParts];
        return parts.Length == 0 ? "" : "?" + string.Join('&', parts);
    }

    /// <summary>The query as a header may have it: what isn't ASCII escaped, the rest as it is.</summary>
    public static string Escape(string query) => NotAscii().Replace(query, match => Uri.EscapeDataString(match.Value));

    /// <summary>
    /// The address of another site as a header may have it: the name of the site in its ASCII form (<c>ü.example</c> is
    /// <c>xn--tda.example</c>), and anything else that isn't ASCII escaped.
    /// </summary>
    public static string EscapeOtherSite(string address)
    {
        Uri uri = new(address);
        if (uri.Host.Length > 0 && uri.IdnHost != uri.Host && address.IndexOf(uri.Host, StringComparison.OrdinalIgnoreCase) is var start and >= 0)
            address = address[..start] + uri.IdnHost + address[(start + uri.Host.Length)..];
        return Escape(address);
    }

    private static string[] PartsOf(string query) => query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);

    private static string NameOf(string part) => Uri.UnescapeDataString(part.Split('=', 2)[0].Replace('+', ' '));

    [GeneratedRegex(@"[^\x00-\x7F]+")]
    private static partial Regex NotAscii();
}
