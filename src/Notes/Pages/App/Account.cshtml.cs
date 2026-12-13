using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Auth;
using Notes.Features.Helpers;
using Notes.Features.Preferences;
using Notes.Features.Preferences.Users;

namespace Notes.Pages.App;

/// <summary>What the editor's script (ConfigEditorView.ts, which the account page shares) is told about the user's preferences.</summary>
public sealed record AccountEditorOptions(string MonacoPath, string Contents, string DefaultContents, string Schema, string SaveUrl);

/// <summary>
/// The account page (<c>/_/Account</c>, docs/preferences/editing.md): the user's whole <c>preferences.json</c> in an editor, resetting the
/// preferences of the browser, logging out. For logged-in users only: for anyone else there is no such page.
/// </summary>
public sealed class AccountModel(UserPreferencesStore store, PreferencesTexts texts, Features.Redirects.RedirectChecks redirectChecks) : PageModel
{
    /// <summary>The script of the page (resetting the browser's own preferences).</summary>
    public const string Script = "Pages/App/Account.js";

    /// <summary>What the editor starts with: the preferences as they are saved, or empty ones.</summary>
    public string Contents { get; private set; } = "";

    /// <summary>What Reset puts into the editor: preferences that set nothing.</summary>
    public static string DefaultContents => UserPreferencesText.Of(UserPreferences.None);

    /// <summary>What is wrong with the saved preferences (which count for nothing until they are fixed), or null.</summary>
    public string? Warning { get; private set; }

    public string Schema => UserPreferencesSchema.Of(texts);

    public AccountEditorOptions EditorOptions(string monacoPath, string saveUrl) => new(monacoPath, Contents, DefaultContents, Schema, saveUrl);

    public IActionResult OnGet()
    {
        if (UserIdOf(User) is not { } userId)
            return NotFound();

        Contents = store.ReadText(userId) ?? DefaultContents;
        if (store.Get(userId) is { Preferences: null } invalid)
            Warning = texts.SavedIsInvalid + "\n" + string.Join("\n", invalid.Errors);
        return Page();
    }

    /// <summary>Saves the text in the body as the user's preferences, with its comments, once all of it is checked. Answers with it as saved.</summary>
    public async Task<IActionResult> OnPostAsync()
    {
        if (UserIdOf(User) is not { } userId)
            return NotFound();

        string? sent;
        try
        {
            sent = await BodyText.ReadAsync(Request.Body, UserPreferencesParser.MaxLength);
        }
        catch (DecoderFallbackException)
        {
            return Failed(StatusCodes.Status400BadRequest, texts.NotUtf8);
        }
        if (sent is null)
            return Failed(StatusCodes.Status413PayloadTooLarge, texts.TooLong);

        // The file always has the same line breaks, whatever the browser's platform sends
        string text = sent.ReplaceLineEndings("\n");
        // (Redirects are also checked against where they are: a keyword that names an entry, a target above the root)
        IReadOnlyList<string> errors = store.SaveText(userId, text, preferences => [.. preferences.Entries.SelectMany((entry, index)
            => redirectChecks.ProblemsOf(entry.Options, entry.Path,
                StrictJson.Join($"{UserPreferencesParser.EntriesKey}[{index}]", UserPreferencesParser.OptionsKey)))]);
        if (errors.Count > 0)
            return Failed(StatusCodes.Status400BadRequest, string.Join("\n", errors));
        return Content(store.ReadText(userId) ?? text, "text/plain; charset=utf-8");
    }

    private static string? UserIdOf(System.Security.Claims.ClaimsPrincipal user) => user.FindFirst(UserClaims.UserId)?.Value;

    private static ObjectResult Failed(int statusCode, string message) => new(message) { StatusCode = statusCode };

}
