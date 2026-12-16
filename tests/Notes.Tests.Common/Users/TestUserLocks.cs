using Notes.Features.Auth.Locking;

namespace Notes.Tests.Common.Users;

/// <summary>Where the tests keep the locked users, in place of Keycloak. <see cref="Fails"/> makes it refuse to keep them, as Keycloak down.</summary>
public sealed class TestUserLocks : IUserLockStore
{
    private readonly Lock _lock = new();
    private readonly HashSet<string> _locked = [];

    /// <summary>Keeps nothing and answers nothing.</summary>
    public bool Fails { get; set; }

    /// <summary>The users locked here, as Keycloak would have them.</summary>
    public HashSet<string> Locked
    {
        get
        {
            lock (_lock)
                return [.. _locked];
        }
    }

    /// <summary>Locks the user here, as an admin would in Keycloak's console (the app finds out on its next refresh).</summary>
    public void LockInConsole(string userId)
    {
        lock (_lock)
            _ = _locked.Add(userId);
    }

    public Task<IReadOnlySet<string>?> LoadAsync(CancellationToken cancellation)
    {
        lock (_lock)
            return Task.FromResult<IReadOnlySet<string>?>(Fails ? null : new HashSet<string>(_locked));
    }

    public Task<bool> SetAsync(string userId, bool locked, CancellationToken cancellation)
    {
        lock (_lock)
        {
            if (Fails)
                return Task.FromResult(false);
            _ = locked ? _locked.Add(userId) : _locked.Remove(userId);
            return Task.FromResult(true);
        }
    }
}
