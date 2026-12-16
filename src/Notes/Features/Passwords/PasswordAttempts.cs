using Notes.Features.Components.Selection;

namespace Notes.Features.Passwords;

/// <summary>
/// Slows down guessing: for each user (or, for someone not logged in, each address) and protected entry, the wrong passwords in a row are
/// counted. The first <see cref="PasswordsConfig.FreeAttempts"/> are answered at once; after that, each needs a wait since the last wrong
/// one, doubling from a second up to <see cref="PasswordsConfig.MaxWaitSeconds"/>. A right password ends the count. Someone who mistypes a few
/// times never notices; a program that guesses gets about one try a minute. Kept in memory: a restart forgets it.
/// Every password someone sends is compared here (<see cref="Check"/>), so that there is no way around the count.
/// </summary>
public sealed class PasswordAttempts(PasswordsConfig settings, TimeProvider time)
{
    /// <summary>How long a count is kept without a new wrong password, after which it starts over.</summary>
    private static readonly TimeSpan ForgottenAfter = TimeSpan.FromHours(1);

    private sealed record Count(int WrongInARow, DateTimeOffset LastWrong);

    private readonly Dictionary<string, Count> _counts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _lock = new();

    /// <summary>
    /// Held while a password is compared, which takes long on purpose: of guesses sent at the same time, each sees what came of the one
    /// before. A requester and entry always have the same one; that some share one only makes them wait for each other now and then.
    /// </summary>
    private readonly Lock[] _comparing = [.. Enumerable.Range(0, 256).Select(_ => new Lock())];

    /// <summary>What came of comparing the passwords of a request.</summary>
    /// <param name="Right">The one that is right, or null.</param>
    /// <param name="Wait">How long to wait before the next, if not all of them could be compared; otherwise null.</param>
    public readonly record struct Result(string? Right, TimeSpan? Wait);

    /// <summary>
    /// Whether one of the passwords is that of the protected entry. They are compared one after the other until one is right, and each wrong
    /// one counts, until the requester has to wait.
    /// </summary>
    public Result Check(string requester, Protection protection, IEnumerable<string> passwords)
    {
        // (Who has to wait anyway doesn't stand in line for that)
        if (WaitBeforeNext(requester, protection) is var waitNow && waitNow > TimeSpan.Zero)
            return new Result(null, waitNow);

        string key = KeyOf(requester, protection);
        lock (_comparing[(uint)StringComparer.OrdinalIgnoreCase.GetHashCode(key) % _comparing.Length])
        {
            foreach (string password in passwords)
            {
                TimeSpan wait = WaitBeforeNext(requester, protection);
                if (wait > TimeSpan.Zero)
                    return new Result(null, wait);
                if (PasswordHashing.Verify(password, protection.Hash))
                {
                    Right(requester, protection);
                    return new Result(password, null);
                }
                Wrong(requester, protection);
            }
            return new Result(null, null);
        }
    }

    /// <summary>How long the requester has to wait before a password for the protected entry is checked; zero if not at all.</summary>
    public TimeSpan WaitBeforeNext(string requester, Protection protection)
    {
        lock (_lock)
        {
            if (!_counts.TryGetValue(KeyOf(requester, protection), out Count? count) || count.WrongInARow < settings.FreeAttempts)
                return TimeSpan.Zero;

            double seconds = Math.Min(Math.Pow(2, count.WrongInARow - settings.FreeAttempts), settings.MaxWaitSeconds);
            TimeSpan left = count.LastWrong + TimeSpan.FromSeconds(seconds) - time.GetUtcNow();
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    private void Wrong(string requester, Protection protection)
    {
        lock (_lock)
        {
            DateTimeOffset now = time.GetUtcNow();
            // (Now and then, so that requesters who never come back don't fill the memory)
            if (_counts.Count > 1000)
                foreach (string stale in _counts.Where(pair => now - pair.Value.LastWrong >= ForgottenAfter).Select(pair => pair.Key).ToList())
                    _ = _counts.Remove(stale);

            string key = KeyOf(requester, protection);
            int before = _counts.TryGetValue(key, out Count? count) && now - count.LastWrong < ForgottenAfter ? count.WrongInARow : 0;
            _counts[key] = new Count(before + 1, now);
        }
    }

    private void Right(string requester, Protection protection)
    {
        lock (_lock)
            _ = _counts.Remove(KeyOf(requester, protection));
    }

    /// <summary>Who the request is counted for: the user, or the address of someone not logged in.</summary>
    public static string RequesterOf(HttpContext context)
        => SelectionHandler.UserIdOf(context.User) is { } userId ? "u:" + userId
            : "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "");

    private static string KeyOf(string requester, Protection protection)
        => requester + "|" + protection.PhysicalPath;
}
