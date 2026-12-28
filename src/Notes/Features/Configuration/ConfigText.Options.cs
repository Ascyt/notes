using Notes.Features.Preferences.Options;

namespace Notes.Features.Configuration;

// The options of a folder or a file as they are changed one by one, without their editor (docs/preferences/redirects.md, Without writing JSON).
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

    /// <summary>
    /// The text without the redirect in the <c>options</c> of the folder, and without <c>redirects</c> if it was the last one. Null if the text
    /// can't be edited or has no such redirect.
    /// </summary>
    /// <param name="shortName">As the options have it.</param>
    public static string? RemoveRedirect(string text, string shortName)
    {
        if (GetProperty(text, ConfigParser.OptionsKey) is not { } options || GetProperty(options, OptionSettings.Redirects) is not { } redirects
            || GetProperty(redirects, shortName) is null || RemoveProperties(redirects, [shortName]) is not { } rest)
            return null;
        string? changed = IsEmptyObject(rest)
            ? RemoveProperties(options, [OptionSettings.Redirects])
            : SetProperty(options, OptionSettings.Redirects, Indented(options, OptionSettings.Redirects, rest));
        return changed is null ? null
            : SetProperty(text, ConfigParser.OptionsKey, IsEmptyObject(changed) ? "{}" : Indented(text, ConfigParser.OptionsKey, changed));
    }

    /// <summary>
    /// The text with the redirect in the <c>options</c> of the folder pinned, or not. Nothing else of it changes, comments included. Null if the text
    /// can't be edited or has no such redirect.
    /// </summary>
    /// <param name="shortName">As the options have it.</param>
    public static string? SetRedirectPinned(string text, string shortName, bool pinned)
    {
        if (GetProperty(text, ConfigParser.OptionsKey) is not { } options || GetProperty(options, OptionSettings.Redirects) is not { } redirects
            || GetProperty(redirects, shortName) is not { } redirect)
            return null;
        // One that is written as its target alone has to say more now
        if (!redirect.StartsWith('{'))
            redirect = $"{{ \"to\": {redirect} }}";
        string? changed = pinned ? SetProperty(redirect, OptionSettings.Pinned, "true") : RemoveProperties(redirect, [OptionSettings.Pinned]);
        return changed is null ? null : SetRedirect(text, shortName, changed);
    }

    /// <summary>
    /// The text with the option in the <c>options</c> of the folder, or of the entry of a file, set to the value (as JSON), or without it for null.
    /// Nothing else changes, comments included, but for the <c>options</c> of a file that have nothing in them any more, which go. Null if the text
    /// can't be edited.
    /// </summary>
    /// <param name="file">The name of the file, or null for the folder.</param>
    /// <param name="setting">A setting that isn't inside of another (<c>pinned</c>, not <c>ordering.by</c>).</param>
    public static string? SetOption(string text, string? file, string setting, string? value)
    {
        string entry = file is null ? text : GetFileBody(text, file) ?? "{}";
        string options = GetProperty(entry, ConfigParser.OptionsKey) ?? "{}";
        if (value is null && GetProperty(options, setting) is null)
            return FileNames(text) is null ? null : text;

        string? changed = value is null ? RemoveProperties(options, [setting]) : SetProperty(options, setting, value);
        if (changed is null)
            return null;
        if (IsEmptyObject(changed))
        {
            if (file is not null)
                return RemoveProperties(entry, [ConfigParser.OptionsKey]) is { } rest ? SetFileBody(text, file, IsEmptyObject(rest) ? "{}" : rest) : null;
            changed = "{}";
        }
        return SetProperty(entry, ConfigParser.OptionsKey, Indented(entry, ConfigParser.OptionsKey, changed)) is not { } changedEntry ? null
            : file is null ? changedEntry
            : SetFileBody(text, file, changedEntry);
    }

    /// <summary>The object with the property, which gets a line of its own if it is the first one.</summary>
    private static string? WithProperty(string objectText, string key, string value)
        => IsEmptyObject(objectText)
            ? $"{{\n    \"{key}\": {value.Replace("\n", "\n    ")}\n}}"
            : SetProperty(objectText, key, Indented(objectText, key, value));
}
