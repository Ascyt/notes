using System.Text;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Notes.Features.Markdown.References;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown;

/// <summary>The links and images of the rendered markdown: where they may lead, and which of them open a new tab.</summary>
internal static class MarkdownLinks
{
    /// <summary>Where a link may lead, apart from the entries (relative addresses).</summary>
    private static readonly HashSet<string> LinkSchemes = ["http", "https", "mailto"];

    /// <summary>Where an image may come from, apart from the entries.</summary>
    private static readonly HashSet<string> ImageSchemes = ["http", "https"];

    /// <summary>
    /// What a link to another site gets: it opens in a new tab, which gets no hold on this one (<c>noopener</c>) and isn't told
    /// which file it came from (<c>noreferrer</c>), as the path of a file may be private.
    /// </summary>
    private const string ExternalLinkRel = "noopener noreferrer";

    /// <summary>A link to another site opens in a new tab. One to the entries (a relative address, or this very host) stays in this one.</summary>
    public static void MarkIfExternal(MarkdownObject link, string? url, string siteHost)
    {
        if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("http" or "https"))
        {
            // "//host/path" has no scheme of its own, but leads to a host all the same
            if (url is null || !url.StartsWith("//", StringComparison.Ordinal) || !Uri.TryCreate("https:" + url, UriKind.Absolute, out uri))
                return;
        }

        if (string.Equals(uri.Host, siteHost, StringComparison.OrdinalIgnoreCase))
            return;

        HtmlAttributes attributes = link.GetAttributes();
        attributes.AddProperty("target", "_blank");
        attributes.AddProperty("rel", ExternalLinkRel);
    }

    /// <summary>
    /// The address of a link or image in a file that is put in place in another one, so that it leads where it does in its own file. A heading
    /// stays one of the page, which has all of both.
    /// </summary>
    public static string? FromFile(string? url, SourceFile file)
    {
        if (file.Address is not { } address || url is null)
            return url;
        // (As browsers see it: without the whitespace and control characters before it, and "\\" is "/")
        ReadOnlySpan<char> text = url.AsSpan().TrimStart(ControlCharactersAndSpace);
        if (text.IsEmpty || text[0] is '/' or '\\' or '#')
            return url;
        int colon = text.IndexOf(':'), firstOther = text.IndexOfAny('/', '?', '#');
        if (colon > 0 && (firstOther < 0 || colon < firstOther))
            return url; // it has a scheme
        return text[0] == '?' ? $"{address}{text}" : $"{address[..(address.LastIndexOf('/') + 1)]}{text}";
    }

    /// <summary>False only if the text has no links with an address. Quick, as for references.</summary>
    public static bool MayBeIn(string markdown) => markdown.Contains("](", StringComparison.Ordinal) || markdown.Contains("]:", StringComparison.Ordinal);

    /// <summary>
    /// The virtual path of what an ordinary link in a file leads to, or null for another site, an address with a query, and a part of the page
    /// itself. Whether anything is there isn't looked up.
    /// </summary>
    /// <param name="directory">The virtual path of the directory the file is in.</param>
    public static string? EntryPathOf(string? url, string directory)
    {
        if (string.IsNullOrEmpty(url) || url[0] == '#' || url.StartsWith("//", StringComparison.Ordinal) || url.AsSpan().ContainsAny('?', ':', '\\'))
            return null;
        return EntryReference.NamesOf(EntryReference.SplitFragment(url).Path, directory) is { } names ? string.Join('/', names) : null;
    }

    private static readonly string ControlCharactersAndSpace = string.Concat(Enumerable.Range(0, ' ' + 1).Select(c => (char)c));

    /// <summary>The address as it may be used in the page: unchanged if it is harmless, otherwise nothing.</summary>
    /// <param name="rawQuery">What an image of the entries gets as its query, to load its bytes.</param>
    public static string SafeUrl(string? url, bool isImage, string rawQuery = "raw")
    {
        if (string.IsNullOrEmpty(url))
            return "";

        // Browsers ignore whitespace and control characters inside the scheme ("java\tscript:"), so those are looked past as well
        StringBuilder compact = new(url.Length);
        foreach (char c in url)
            if (c > ' ' && c != '\u007f')
                compact.Append(c);

        string text = compact.ToString();
        int colon = text.IndexOf(':');
        int firstOther = text.AsSpan().IndexOfAny('/', '?', '#');
        bool hasScheme = colon > 0 && (firstOther < 0 || colon < firstOther);
        if (hasScheme)
            return (isImage ? ImageSchemes : LinkSchemes).Contains(text[..colon].ToLowerInvariant()) ? url : "";

        // A link to a heading of this page leads to the id it was given
        if (!isImage && url.StartsWith('#') && url.Length > 1)
            return "#" + MarkdownAttributes.IdPrefix + url[1..];

        // A page of the app (an image of them too) is the file's own page. Its bytes are at ?raw.
        if (isImage && !url.StartsWith("//", StringComparison.Ordinal) && !text.Contains('?'))
        {
            int fragment = url.IndexOf('#');
            return fragment < 0 ? url + "?" + rawQuery : url.Insert(fragment, "?" + rawQuery);
        }

        return url;
    }
}
