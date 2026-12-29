using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Notes.Features.Auth;
using Notes.Features.Bridges;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Users;

namespace Notes.Features.Preferences.Resolution;

/// <summary>
/// The options of entries as they are for a user, in the request that is answered: with their preferences, and with the options of the
/// address once the page has checked them (<see cref="TakeAddress"/>). Everything that applies an option asks here.
/// </summary>
public sealed class EntryOptions(OptionResolver resolver, UserPreferencesStore users, EntryLocations locations, OptionTexts texts,
    IHttpContextAccessor accessor)
{
    /// <summary>Where the request keeps the options of its address, once they were checked.</summary>
    private static readonly object AddressKey = new();

    /// <summary>
    /// The preferences of the user that count (none for someone who isn't logged in, or whose file is invalid, and hardly any while the user has
    /// disabled them).
    /// </summary>
    public UserPreferences? PreferencesOf(ClaimsPrincipal user) => SavedPreferencesOf(user)?.Counting;

    /// <summary>Whether the user hasn't disabled their preferences. Those of the browser count for anyone who isn't logged in.</summary>
    public bool ArePreferencesEnabled(ClaimsPrincipal user) => SavedPreferencesOf(user) is not { Enabled: false };

    /// <summary>Why something can't be saved in the user's own preferences, as it would have no effect, or null if it can.</summary>
    public string? WhyNotSavedForUser(ClaimsPrincipal user) => ArePreferencesEnabled(user) ? null : texts.PreferencesDisabled;

    /// <summary>What the user has set, whether it counts now or not.</summary>
    private UserPreferences? SavedPreferencesOf(ClaimsPrincipal user)
        => user.FindFirst(UserClaims.UserId)?.Value is { } id ? users.Get(id).Preferences : null;

    /// <summary>The options of the entry (physical path; need not exist) for the user.</summary>
    public ResolvedOptions For(ClaimsPrincipal user, string physicalPath, bool isDirectory)
        => resolver.Resolve(physicalPath, isDirectory, PreferencesOf(user), AddressFor(user));

    /// <summary>The same without the options of the address: what counts wherever the entry is opened by its plain address.</summary>
    public ResolvedOptions WithoutAddressFor(ClaimsPrincipal user, string physicalPath, bool isDirectory)
        => resolver.Resolve(physicalPath, isDirectory, PreferencesOf(user), address: null);

    /// <summary>One setting of the entry (physical path; need not exist) for the user, for what asks for many entries.</summary>
    public ResolvedSetting SettingFor(ClaimsPrincipal user, string physicalPath, bool isDirectory, string setting)
        => resolver.ResolveOne(physicalPath, isDirectory, setting, PreferencesOf(user), AddressFor(user));

    /// <summary>The options of the entry itself (its title, whether it is pinned) for the user.</summary>
    public EntryOnlyOptions EntryOnlyFor(ClaimsPrincipal user, string physicalPath, bool isDirectory)
        => resolver.ResolveEntryOnly(physicalPath, isDirectory, PreferencesOf(user));

    /// <summary>Whether the entry itself is pinned for the user, and by which layers.</summary>
    public EntryPin PinOf(ClaimsPrincipal user, string physicalPath, bool isDirectory)
        => resolver.PinOf(physicalPath, isDirectory, PreferencesOf(user));

    /// <summary>The redirects of the directory (physical path) for the user.</summary>
    public IReadOnlyDictionary<string, ResolvedRedirect> RedirectsOf(ClaimsPrincipal user, string physicalDirectory)
        => resolver.RedirectsOf(physicalDirectory, PreferencesOf(user));

    /// <summary>
    /// Whether the name is a short name of a redirect in the directory (physical path), for the user or for anyone. The user's own count also
    /// while preferences are disabled: an entry of the name would be in the way once they are enabled again.
    /// </summary>
    public bool IsShortNameIn(ClaimsPrincipal user, string physicalDirectory, string name)
        => resolver.ShortNamesOf(physicalDirectory, SavedPreferencesOf(user)).Contains(name);

    /// <summary>
    /// Reads the options of the address of the page of the entry (a GET; a request of another method never has any) and keeps them for the
    /// rest of the request. Returns the answer if they can't be used: a value an option doesn't take, or one a forced option sets otherwise
    /// (400, with the reason). A <c>lock</c> that a forced one sets otherwise is left out instead: the answer would tell of the lock
    /// (docs/preferences/locks.md, What is told about a lock).
    /// </summary>
    public IActionResult? TakeAddress(HttpContext context, string physicalPath, bool isDirectory)
    {
        (OptionsBlock? block, string? error) = AddressOptions.Read(context.Request.Query, texts);
        if (block is null)
            return new BadRequestObjectResult(error);
        if (block.IsEmpty)
            return null;

        Dictionary<string, System.Text.Json.Nodes.JsonNode?> settings = new(block.Settings, StringComparer.Ordinal);
        foreach (string setting in AddressOptions.AgainstForced(block, resolver.ForcedOf(physicalPath, isDirectory)))
        {
            if (setting != OptionSettings.Lock)
                return new BadRequestObjectResult(texts.ForcedInAddress(NameInQuery(context, setting)));
            _ = settings.Remove(setting);
        }

        context.Items[AddressKey] = new AddressBlock(locations.ToVirtualPath(physicalPath), block with { Settings = settings });
        return null;
    }

    /// <summary>The options of the address, for the user of the request only (a page made for them).</summary>
    private AddressBlock? AddressFor(ClaimsPrincipal user)
    {
        try
        {
            return accessor.HttpContext is { } context && ReferenceEquals(context.User, user) ? context.Items[AddressKey] as AddressBlock : null;
        }
        catch (ObjectDisposedException)
        {
            // The request ended just now, and this is work of it that goes on: as for any that is over
            return null;
        }
    }

    /// <summary>The setting's parameter as the query writes it (case is ignored there).</summary>
    private static string NameInQuery(HttpContext context, string setting)
        => context.Request.Query.Keys.FirstOrDefault(key => string.Equals(key, setting, StringComparison.OrdinalIgnoreCase)) ?? setting;
}
