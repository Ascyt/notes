using Notes.Features.Preferences.Options;

namespace Notes.Features.Configuration;

// The options of a folder as they are changed one by one, without its editor (docs/preferences/redirects.md, Without writing JSON).
public static partial class ConfigText
{
    /// <summary>
    /// The text with the redirect in the <c>options</c> of the folder. Nothing else changes, comments included. Null if the text can't be edited.
    /// </summary>
    /// <param name="shortName">One that a redirect may have, so nothing in it has to be escaped (<see cref="RedirectTargets.IsShortName"/>).</param>
    /// <param name="redirect">What it is set to, as JSON.</param>
    /// <param name="replaced">The short name as the options have it already, if they do: case is ignored, and it can't be there twice.</param>
    public static string? SetRedirect(string text, string shortName, string redirect, string? replaced = null)
    {
        string options = GetProperty(text, ConfigParser.OptionsKey) ?? "{}";
        string redirects = GetProperty(options, OptionSettings.Redirects) ?? "{}";
        if (replaced is not null && replaced != shortName)
            redirects = RemoveProperties(redirects, [replaced]) ?? redirects;

        // From the inside out
        return WithProperty(redirects, shortName, redirect) is { } changedRedirects
            && WithProperty(options, OptionSettings.Redirects, changedRedirects) is { } changedOptions
                ? WithProperty(text, ConfigParser.OptionsKey, changedOptions)
                : null;
    }

    /// <summary>The object with the property, which gets a line of its own if it is the first one.</summary>
    private static string? WithProperty(string objectText, string key, string value)
        => IsEmptyObject(objectText)
            ? $"{{\n    \"{key}\": {value.Replace("\n", "\n    ")}\n}}"
            : SetProperty(objectText, key, Indented(objectText, key, value));
}
