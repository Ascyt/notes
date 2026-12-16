using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Auth.Locking;
using Notes.Tests.Common;

namespace Notes.Tests.Unit.Administration;

/// <summary>Who counts as locked while the store (Keycloak) hasn't answered since the app started.</summary>
public sealed class LockedUsersTests
{
    private static readonly CancellationToken Cancellation = TestContext.Current.CancellationToken;

    // Locked before the app started, which only their token says until the store answers
    private static readonly TestUser LockedBefore = Users.Bob with { Roles = [LockedUsers.RoleName] };

    private readonly TestUserLocks _store = new() { Fails = true };
    private readonly LockedUsers _lockedUsers;

    public LockedUsersTests()
    {
        _store.LockInConsole(LockedBefore.Sub!);
        _lockedUsers = new LockedUsers(_store, TimeProvider.System, NullLogger<LockedUsers>.Instance);
    }

    private bool IsLocked(TestUser user) => _lockedUsers.IsLocked(user.ToPrincipal());

    private Task<UserLockOutcome> SetAsync(TestUser user, bool locked)
        => _lockedUsers.SetAsync(Users.Admin.ToPrincipal(), user.ToPrincipal(), locked, Cancellation);

    [Fact]
    public async Task Locking_someone_unlocks_nobody_else()
    {
        Assert.True(IsLocked(LockedBefore));

        Assert.Equal(UserLockOutcome.OnlyUntilRestart, await SetAsync(Users.Alice, true));

        Assert.True(IsLocked(Users.Alice));
        Assert.True(IsLocked(LockedBefore));
    }

    [Fact]
    public async Task Someone_locked_by_their_token_can_be_unlocked()
    {
        _ = await SetAsync(LockedBefore, false);

        Assert.False(IsLocked(LockedBefore));
    }

    [Fact]
    public async Task Once_the_store_takes_a_lock_it_is_also_asked_who_else_is_locked()
    {
        _store.Fails = false;

        Assert.Equal(UserLockOutcome.Kept, await SetAsync(Users.Alice, true));

        Assert.True(IsLocked(Users.Alice));
        // (Their token may be from before they were locked)
        Assert.True(IsLocked(Users.Bob));
    }
}
