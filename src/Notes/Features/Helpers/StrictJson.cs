using System.Text.Json;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Helpers;

/// <summary>
/// Reading the JSON that users and admins write (configurations, preferences): comments are allowed, nothing else is guessed at. Unknown or
/// repeated properties and missing required ones are errors, worded by <see cref="OptionTexts"/>.
/// </summary>
public static class StrictJson
{
    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = false,
        MaxDepth = 16
    };

    /// <summary>The text as a document, or null (with the error added) if it is empty, longer than <paramref name="maxLength"/> or not JSON.</summary>
    public static JsonDocument? Open(string text, int maxLength, OptionTexts texts, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            errors.Add(texts.Empty);
            return null;
        }

        if (text.Length > maxLength)
        {
            errors.Add(texts.TooLong);
            return null;
        }

        try
        {
            return JsonDocument.Parse(text, DocumentOptions);
        }
        catch (JsonException e)
        {
            // The message is meant for programmers: it says where on its own, and tells to change options that are not the user's to change
            string message = e.Message.Split(" LineNumber:")[0].Split(" Path:")[0].Replace(" Change the reader options.", "")
                .Replace(", when isFinalBlock is true", "");
            errors.Add(e.LineNumber is { } line
                ? texts.NotJson((int)line + 1, (e.BytePositionInLine ?? 0) + 1, message)
                : texts.NotJsonAnywhere(message));
            return null;
        }
    }

    /// <summary>
    /// The properties of the object by name. Reports (and returns null for) anything but an object, and a property that is not allowed, is
    /// there twice or is missing although required. Comments between the properties are not part of the value, they are skipped.
    /// </summary>
    public static Dictionary<string, JsonElement>? ReadObject(JsonElement element, string path, IReadOnlyCollection<string> allowed,
        IReadOnlyCollection<string> required, OptionTexts texts, List<string> errors)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            errors.Add(texts.NotAnObject(path));
            return null;
        }

        Dictionary<string, JsonElement> properties = new(StringComparer.Ordinal);
        bool valid = true;
        foreach (JsonProperty property in element.EnumerateObject())
        {
            string propertyPath = Join(path, property.Name);
            if (!allowed.Contains(property.Name))
            {
                errors.Add(texts.UnknownProperty(propertyPath, allowed));
                valid = false;
            }
            else if (!properties.TryAdd(property.Name, property.Value))
            {
                errors.Add(texts.Repeated(propertyPath));
                valid = false;
            }
        }

        foreach (string key in required.Where(key => !properties.ContainsKey(key)))
        {
            errors.Add(texts.Required(Join(path, key)));
            valid = false;
        }

        return valid ? properties : null;
    }

    /// <summary>Where a property is (<c>perms.inherit</c>), from where its object is ("" for the root).</summary>
    public static string Join(string path, string key) => path == "" ? key : path + "." + key;
}
