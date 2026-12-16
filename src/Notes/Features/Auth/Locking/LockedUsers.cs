using System.Security.Claims;

namespace Notes.Features.Auth.Locking;

/// <summary>What became of locking or unlocking a user.</summary>
public enum UserLockOutcome
{
    /// <summary>Not allowed: only admins lock, and nobody locks an admin.</summary>
    Refused,

    /// <summary>Done, and kept where the locks are kept (Keycloak).</summary>
    Kept,

    /// <summary>Done, but it couldn't be kept (Keycloak didn't take it): it holds until the app restarts.</summary>
    OnlyUntilRestart,
}

/// <summary>
/// The locked users: an admin locked them (in the list of open tabs), and they may still read everything they may read otherwise, but change
/// nothing, as if every permission to write, create or delete were taken from them (<see cref="EntryAccess"/> asks here). Admins can't be
/// locked. Kept in <see cref="IUserLockStore"/> (Keycloak's role <see cref="RoleName"/>), and known here, as asking on every request would be
/// too slow: read at startup and again every <see cref="RefreshEvery"/>, so a lock given or taken in Keycloak's console holds a minute later.
/// </summary>
/// <remarks>
/// Until the store answered once (Keycloak down at startup), a user counts as locked whose token has the role, unless it was changed here.
/// </remarks>
public sealed class LockedUsers(IUserLockStore store, TimeProvider time, ILogger<LockedUsers> logger) : BackgroundService
{
    /// <summary>The realm role of the locked users in Keycloak.</summary>
    public const string RoleName = "locked";

    public const string RoleDescription = "Can read what they may read in the notes, but change nothing (locked by an admin)";

    public static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(1);

    private readonly Lock _lock = new();
    // Null until the store answered once
    private HashSet<string>? _locked;
    // What was changed here but isn't kept in the store (yet, or as it couldn't be): it holds over what the store says, until the app restarts
    private readonly Dictionary<string, bool> _notKept = [];

    /// <summary>A user was locked or unlocked (also in Keycloak, found out on a refresh).</summary>
    public event Action? Changed;

    /// <summary>Whether the user is locked. Never an admin, nor someone who isn't logged in (who may change nothing anyway).</summary>
    public bool IsLocked(ClaimsPrincipal user)
    {
        if (user.IsInRole(AppAccess.AdminRole) || user.FindFirst(UserClaims.UserId)?.Value is not { } userId)
            return false;
        lock (_lock)
            return _notKept.TryGetValue(userId, out bool isLocked) ? isLocked : _locked?.Contains(userId) ?? user.IsInRole(RoleName);
    }

    /// <summary>
    /// Locks or unlocks the user (<paramref name="target"/>: any principal of theirs, as one of their pages has it), if <paramref name="by"/> is
    /// an admin and the user isn't.
    /// </summary>
    public async Task<UserLockOutcome> SetAsync(ClaimsPrincipal by, ClaimsPrincipal target, bool locked, CancellationToken cancellation)
    {
        if (!by.IsInRole(AppAccess.AdminRole) || target.IsInRole(AppAccess.AdminRole) || target.FindFirst(UserClaims.UserId)?.Value is not { } userId)
            return UserLockOutcome.Refused;

        // Here first: it holds at once, whatever the store answers
        lock (_lock)
        {
            // (Not made here while it is null: everyone else would count as unlocked)
            _ = locked ? _locked?.Add(userId) : _locked?.Remove(userId);
            _notKept[userId] = locked;
        }
        TellChanged();
        logger.LogWarning("{admin} {change} the user {user}", by.FindFirst(UserClaims.UserName)?.Value, locked ? "locked" : "unlocked",
            target.FindFirst(UserClaims.UserName)?.Value ?? userId);

        bool kept = await store.SetAsync(userId, locked, cancellation);
        bool wasRead;
        lock (_lock)
            wasRead = _locked is not null;
        // It answers now, for the first time
        if (kept && !wasRead)
            await RefreshAsync(cancellation);
        lock (_lock)
        {
            // (Unless it was changed again meanwhile, or nothing but this says it, as the store still wasn't read)
            if (kept && _locked is not null && _notKept.TryGetValue(userId, out bool latest) && latest == locked)
                _ = _notKept.Remove(userId);
        }
        return kept ? UserLockOutcome.Kept : UserLockOutcome.OnlyUntilRestart;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await RefreshAsync(stoppingToken);
            try
            {
                await Task.Delay(RefreshEvery, time, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>Reads the locked users from the store again (what couldn't be kept there holds over it).</summary>
    public async Task RefreshAsync(CancellationToken cancellation)
    {
        IReadOnlySet<string>? stored;
        try
        {
            stored = await store.LoadAsync(cancellation);
        }
        catch (Exception e) when (!cancellation.IsCancellationRequested)
        {
            logger.LogError(e, "Could not read the locked users");
            return;
        }
        if (stored is null)
            return;

        bool changed;
        lock (_lock)
        {
            HashSet<string> locked = [.. stored];
            foreach ((string userId, bool isLocked) in _notKept)
                _ = isLocked ? locked.Add(userId) : locked.Remove(userId);
            // (The first answer may differ from what the tokens said)
            changed = _locked is null || !_locked.SetEquals(locked);
            _locked = locked;
        }
        if (changed)
            TellChanged();
    }

    private void TellChanged()
    {
        try
        {
            Changed?.Invoke();
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not tell that a user was locked or unlocked");
        }
    }
}
