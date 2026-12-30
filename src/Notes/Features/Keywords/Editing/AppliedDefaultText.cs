using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Notes.Features.Markdown.References;

namespace Notes.Features.Keywords.Editing;

/// <summary>What applies to the keywords of an entry, written as a single directory would set it.</summary>
public static class AppliedDefaultText
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, IndentSize = 4, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>"" if nothing is set.</summary>
    public static string Of(KeywordDefault applies)
    {
        KeywordStyle style = applies.Style;
        JsonObject text = [];
        if (applies.NamePrefix != "")
            text[KeywordsParser.NamePrefixKey] = applies.NamePrefix;
        if (style.Type is { } type)
            text[KeywordsParser.TypeKey] = EntryReference.Types.First(known => known.Value == type).Key;
        if (style.Title is { } title)
            text[KeywordsParser.TitleKey] = title.Value;
        if (style.IncludeWhitespace is { } includeWhitespace)
            text[KeywordsParser.IncludeWhitespaceKey] = includeWhitespace;
        if (style.RequireExplicitTag is { } requireExplicitTag)
            text[KeywordsParser.RequireExplicitTagKey] = requireExplicitTag;
        if (style.EditorColor is { } editorColor)
            text[KeywordsParser.EditorColorKey] = editorColor.ToString();
        if (style.PreviewColor is { } previewColor)
            text[KeywordsParser.PreviewColorKey] = previewColor.Value?.ToString();
        if (style.InplaceColor is { } inplaceColor)
            text[KeywordsParser.InplaceColorKey] = inplaceColor.Value?.ToString();
        return text.Count == 0 ? "" : text.ToJsonString(Options);
    }
}
