namespace Notes.Features.Auth.Locking;

/// <summary>Where it is kept which users are locked (<see cref="LockedUsers"/>): Keycloak (<see cref="KeycloakUserLocks"/>), or the tests' own.</summary>
public interface IUserLockStore
{
    /// <summary>The ids of the locked users, or null if they couldn't be had (logged).</summary>
    Task<IReadOnlySet<string>?> LoadAsync(CancellationToken cancellation);

    /// <summary>Locks or unlocks the user; false if that couldn't be kept (logged).</summary>
    Task<bool> SetAsync(string userId, bool locked, CancellationToken cancellation);
}
