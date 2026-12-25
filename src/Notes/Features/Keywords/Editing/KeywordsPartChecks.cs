using System.Text;
using System.Text.Json;
using Notes.Features.Configuration;

namespace Notes.Features.Keywords.Editing;

/// <summary>
/// Checks one part of a <c>.keywords.json</c> on its own: a text as it is typed, which is a single value. What is wrong with the other parts of
/// the file, or with those of its files, is no reason to refuse it.
/// </summary>
public sealed class KeywordsPartChecks(Config config, ConfigTexts configTexts, KeywordsDialogTexts texts)
{
    /// <summary>What the part says ("" sets nothing), or what is wrong with it.</summary>
    /// <param name="key"><see cref="KeywordsParser.KeywordsKey"/> (also of a file), <c>default</c> or <c>includeFrom</c>.</param>
    public ParseResult<DirectoryKeywords> Read(string key, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return ParseResult<DirectoryKeywords>.Ok(DirectoryKeywords.None);

        // First alone: so that the lines of a message are those of the part, and nothing gets into the file that is more than its value
        ConfigProblems problems = new(configTexts);
        using (JsonDocument? document = problems.Open(text))
            if (document is null)
                return ParseResult<DirectoryKeywords>.Failed(problems);
        if (HasCommentOutside(text))
            return ParseResult<DirectoryKeywords>.Failed([texts.CommentOutside]);

        return KeywordsParser.Parse($"{{ \"{ConfigParser.VersionKey}\": \"{KeywordsVersions.Current}\", \"{key}\": {text}\n}}", configTexts,
            config.Limits.MaxPathBytes);
    }

    // (Only the value is kept and shown. One after it, on its line, would also take in the comma that follows)
    private static bool HasCommentOutside(string text)
    {
        Utf8JsonReader reader = new(Encoding.UTF8.GetBytes(text), new JsonReaderOptions { CommentHandling = JsonCommentHandling.Allow });
        _ = reader.Read();
        if (reader.TokenType == JsonTokenType.Comment)
            return true;
        // (Not Skip, which takes a comment for the value)
        while (reader.CurrentDepth > 0 || reader.TokenType is JsonTokenType.StartArray or JsonTokenType.StartObject)
            _ = reader.Read();
        return reader.Read();
    }
}
