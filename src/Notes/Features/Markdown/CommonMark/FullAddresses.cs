using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown.CommonMark;

/// <summary>The links and images of a file with their full addresses, as a relative one leads nowhere elsewhere.</summary>
/// <param name="page">The full address of the file, which its relative addresses lead from.</param>
/// <param name="rawQuery">What an image of the entries gets as its query, to load its bytes (of the state that is shown).</param>
public sealed class FullAddresses(Uri page, string rawQuery)
{
    /// <summary>
    /// The address as it is written elsewhere: unchanged if it leads there anyway (or to a heading of the file itself), and empty if it is none
    /// that the rendered file would lead to either.
    /// </summary>
    /// <param name="file">The file it is written in.</param>
    public string Of(string url, bool isImage, SourceFile file)
    {
        if (url.StartsWith('#'))
            return url;
        string? fromFile = MarkdownLinks.FromFile(url, file);
        string safe = MarkdownLinks.SafeUrl(fromFile, isImage, rawQuery);
        // (With a scheme, or "//host": SafeUrl leaves these as they are, and gives an image of the entries its query)
        bool isElsewhere = safe == fromFile && (safe.StartsWith("//", StringComparison.Ordinal) || Uri.TryCreate(safe, UriKind.Absolute, out Uri? there)
            && there.Scheme is "http" or "https" or "mailto" && !safe.StartsWith('/'));
        return safe == "" || isElsewhere ? safe : OfEntry(safe);
    }

    /// <summary>The full address of one within the site. Brackets are escaped, as they would end it in a link.</summary>
    public string OfEntry(string address)
        => Uri.TryCreate(page, address, out Uri? full)
            ? full.AbsoluteUri.Replace("(", "%28", StringComparison.Ordinal).Replace(")", "%29", StringComparison.Ordinal) : "";
}
