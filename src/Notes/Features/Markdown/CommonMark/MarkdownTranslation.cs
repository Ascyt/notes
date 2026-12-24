namespace Notes.Features.Markdown.CommonMark;

/// <summary>A file as Markdown for elsewhere (docs/usage/commonmark.md).</summary>
/// <param name="Text">The translation, or null if there is none.</param>
/// <param name="WhyNone">Why there is none.</param>
public sealed record MarkdownTranslation(string? Text, string? WhyNone)
{
    /// <summary>The parameter that asks for it, of a file (GET) or of a text that isn't saved (POST).</summary>
    public const string Parameter = "commonMark";

    public static MarkdownTranslation None(string why) => new(null, why);
}
