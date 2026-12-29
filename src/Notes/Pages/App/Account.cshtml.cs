using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Auth;
using Notes.Features.Helpers;
using Notes.Features.Preferences;
using Notes.Features.Preferences.Users;

namespace Notes.Pages.App;

/// <summary>
/// The account page (<c>/_/Account</c>, docs/preferences/editing.md): whether the user's preferences count, resetting those of the browser,
/// logging out, and for <c>?preferences</c> all of the user's preferences in an editor. For logged-in users only: for anyone else there is no
/// such page.
/// </summary>
public sealed class AccountModel(UserPreferencesStore store, PreferencesTexts texts, AccountTexts accountTexts,
    Features.Redirects.RedirectChecks redirectChecks) : PageModel
{
    /// <summary>The script of the page (the switch, resetting the local preferences).</summary>
    public const string Script = "Pages/App/Account.js";

    /// <summary>Asks for the editor of all preferences, and saves them (POST).</summary>
    public const string PreferencesParameter = "preferences";

    /// <summary>Enables (<c>true</c>) or disables (<c>false</c>) the preferences (POST).</summary>
    public const string EnableParameter = "enablePreferences";

    /// <summary>The editor of all preferences, if the page is asked for it.</summary>
    public _AccountPreferences? Preferences { get; private set; }

    public bool ArePreferencesEnabled { get; private set; }

    /// <summary>What is wrong with the saved preferences (which count for nothing until they are fixed), or null.</summary>
    public string? Warning { get; private set; }

    public IActionResult OnGet()
    {
        if (UserIdOf(User) is not { } userId)
            return NotFound();

        UserPreferencesState state = store.Get(userId);
        ArePreferencesEnabled = state.Preferences is not { Enabled: false };
        if (state.Preferences is null)
            Warning = texts.SavedIsInvalid + "\n" + string.Join("\n", state.Errors);
        if (Request.Query.ContainsKey(PreferencesParameter))
        {
            string empty = UserPreferencesText.Of(UserPreferences.None);
            Preferences = new _AccountPreferences
            {
                Contents = store.ReadText(userId) ?? empty,
                DefaultContents = empty,
                Schema = UserPreferencesSchema.Of(texts),
                Warning = Warning,
                AreDisabled = !ArePreferencesEnabled
            };
        }
        return Page();
    }

    /// <summary>Saves all preferences, or enables or disables them, whichever of the two the address says.</summary>
    public async Task<IActionResult> OnPostAsync()
    {
        if (UserIdOf(User) is not { } userId)
            return NotFound();

        bool savesAll = Request.Query.ContainsKey(PreferencesParameter);
        bool switches = Request.Query.ContainsKey(EnableParameter);
        if (savesAll == switches)
            return BadRequest();
        return savesAll ? await SaveAllAsync(userId) : Switch(userId, Request.Query[EnableParameter].ToString());
    }

    private IActionResult Switch(string userId, string value)
    {
        if (value is not ("true" or "false"))
            return BadRequest();
        return store.SetEnabled(userId, value == "true") is { Count: > 0 }
            ? Failed(StatusCodes.Status409Conflict, accountTexts.CantSwitchWhileInvalid)
            : new NoContentResult();
    }

    /// <summary>Saves the text in the body as the user's preferences, with its comments, once all of it is checked. Answers with it as saved.</summary>
    private async Task<IActionResult> SaveAllAsync(string userId)
    {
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
        // (Redirects are also checked against where they are: a short name that names an entry, a target above the root)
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
