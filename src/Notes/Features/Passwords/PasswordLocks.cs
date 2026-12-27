using System.Text;
using Notes.Features.Bridges;
using Notes.Features.Configuration;

namespace Notes.Features.Passwords;

/// <summary>
/// Decides whether a path is locked by a password for the request that is being answered: the entry or a directory above it has a password
/// (<see cref="ProtectionsOf"/>), and the browser hasn't unlocked it (<see cref="PasswordUnlocks"/>), nor does the request bring it along
/// in the <see cref="HeaderName"/> header (for programs, which shouldn't have to go through the dialog). A locked path is one nobody may
/// read or change, admins included: <see cref="Auth.EntryAccess"/> asks here before anything else.
/// </summary>
/// <remarks>
/// Outside of a request (a background job) nothing is unlocked, unless the job carries the unlocks of the request that started it
/// (<see cref="UnlocksForLater"/>, <see cref="WithUnlocks"/>). The page of an entry asks whether the user may know of it as if nothing
/// were locked (<see cref="IgnoringLocks"/>), so that it can ask for the password instead of answering as if the entry weren't there.
/// </remarks>
/// <param name="witnesses">Told the passwords from the header that are right (encrypted archives need them).</param>
public sealed class PasswordLocks(PasswordUnlocks unlocks, PasswordAttempts attempts, FolderConfigStore store, EntryLocations locations,
    IHttpContextAccessor accessor, IEnumerable<IPasswordWitness>? witnesses = null)
{
    /// <summary>The header in which a request may bring passwords along, one in each (a request may need several), each in base64 of its UTF-8.</summary>
    public const string HeaderName = "X-Notes-Password";

    /// <summary>How many of the passwords a request brings are checked at most (each check takes a while, on purpose).</summary>
    private const int MaxHeaderChecks = 16;

    private static readonly AsyncLocal<int> IgnoringDepth = new();

    /// <summary>The unlocks of the request that started the work on this flow, once that request may have ended (<see cref="WithUnlocks"/>).</summary>
    private static readonly AsyncLocal<Func<Protection, bool>?> CarriedUnlocks = new();

    /// <summary>As <see cref="CarriedUnlocks"/>: unlocks something for the browser of that request (<see cref="CarryBeyondRequest"/>).</summary>
    private static readonly AsyncLocal<Action<Protection>?> CarriedUnlocking = new();

    private sealed class HeaderChecks
    {
        public Dictionary<Protection, bool> Results { get; } = [];
        public int Count { get; set; }

        /// <summary>The passwords that were right for something.</summary>
        public HashSet<string> Right { get; } = [];

        /// <summary>How long the requester has to wait before a password they brought along can be checked, if one couldn't be.</summary>
        public TimeSpan? Wait { get; set; }
    }

    /// <summary>Until the result is disposed, nothing counts as locked (on this flow of the request only).</summary>
    public IDisposable IgnoringLocks()
    {
        IgnoringDepth.Value++;
        return new Ending(() => IgnoringDepth.Value--);
    }

    /// <summary>
    /// The protections that apply to the path, the outermost first: those of the directories above it (across bridges) and the entry's own (a
    /// directory's in its configuration, a file's, or a path that isn't there yet, in the entry of its folder). A configuration that isn't
    /// valid says nothing here (only admins get anything there anyway).
    /// </summary>
    /// <param name="configOf">The configuration of a folder (physical path): as it is now, or as it was (an earlier state).</param>
    public List<Protection> ProtectionsOf(string physicalPath, Func<string, FolderConfigState> configOf, bool isDirectory)
    {
        List<Protection> protections = [];
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(physicalPath));
        if (!locations.Contains(path))
            return protections;

        // The entry's own, if it is a file: in the entry of its folder
        string? folder = path;
        if (!isDirectory)
        {
            folder = locations.ParentOf(path);
            if (folder is not null && configOf(folder).Config?.FindFile(Path.GetFileName(path))?.PasswordHash is { } fileHash)
                protections.Add(new Protection(path, fileHash));
        }

        // Then the folder's and each one's above, up to the root. (An archived folder's is that of the folder, zipped or unzipped: its unzipped
        // copy is the same entry, so what was unlocked stays unlocked when it is unzipped.)
        for (; folder is not null; folder = locations.ParentOf(folder))
            if (configOf(folder).Config?.PasswordHash is { } hash)
                protections.Add(new Protection(locations.ConfigDirectoryOf(folder), hash));

        protections.Reverse();
        return protections;
    }

    /// <summary>Whether the path is locked for the request that is being answered (see <see cref="ProtectionsOf"/> for the parameters).</summary>
    public bool IsLocked(string physicalPath, Func<string, FolderConfigState> configOf, bool isDirectory)
        => IgnoringDepth.Value == 0 && ProtectionsOf(physicalPath, configOf, isDirectory).Any(protection => !IsUnlocked(protection));

    /// <summary>
    /// The outermost protection that locks the entry as it is now, or null. What is above the path counts whether or not the path exists; its
    /// own password only if it does (a leftover entry of a file that is gone tells nothing).
    /// </summary>
    public Protection? FirstLocked(string physicalPath)
    {
        bool isDirectory = locations.IsShownDirectory(physicalPath) || Directory.Exists(physicalPath);
        bool exists = isDirectory || File.Exists(physicalPath);
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(physicalPath));
        return ProtectionsOf(path, store.Get, isDirectory)
            .Where(protection => exists || !string.Equals(protection.PhysicalPath, path, StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault(protection => !IsUnlocked(protection));
    }

    /// <summary>Whether the entry has a password of its own (not only one of a directory above), as it is now.</summary>
    public bool HasOwnPassword(string physicalPath, bool isDirectory)
    {
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(physicalPath));
        if (isDirectory)
            return store.Get(path).Config?.PasswordHash is not null;
        return locations.ParentOf(path) is { } folder
               && store.Get(folder).Config?.FindFile(Path.GetFileName(path))?.PasswordHash is not null;
    }

    /// <summary>
    /// The entries along the path (it, and the directories above it) whose password the request has unlocked, as it is now: those an open lock
    /// marks.
    /// </summary>
    public List<string> UnlockedAlong(string physicalPath, bool isDirectory)
        => [.. ProtectionsOf(physicalPath, store.Get, isDirectory).Where(IsUnlocked).Select(protection => protection.PhysicalPath)];

    /// <summary>
    /// Whether the request that is being answered has the protection unlocked (also by bringing the password along); in work that carries the
    /// unlocks of the request that started it, whether those have.
    /// </summary>
    public bool IsUnlocked(Protection protection)
        => CarriedUnlocks.Value is { } carried ? carried(protection) : accessor.HttpContext is { } context && IsUnlocked(context, protection);

    /// <summary>
    /// The unlocks of the request that is being answered, for work it starts that goes on after it (<see cref="WithUnlocks"/>): what its browser
    /// has unlocked (as it is when asked), and the passwords its header brought that were right. Asked inside the request.
    /// </summary>
    public Func<Protection, bool> UnlocksForLater()
    {
        if (accessor.HttpContext is not { } context)
            return _ => false;
        Func<Protection, bool> browser = unlocks.ForLater(context);
        // The passwords of the header: those the request checked as they were, the others checked as they come up, each protection once and
        // no more of them than a request checks (each check takes a while, on purpose)
        HeaderChecks checks = context.Items[typeof(HeaderChecks)] as HeaderChecks ?? new HeaderChecks();
        System.Collections.Concurrent.ConcurrentDictionary<Protection, bool> fromHeader = new(checks.Results);
        // (Those that were right for another entry last, as each wrong one counts)
        List<string> headerPasswords = [.. HeaderPasswordsOf(context).OrderBy(checks.Right.Contains)];
        int checkedLater = checks.Count;
        // (The request may be over by the time they are checked)
        string requester = PasswordAttempts.RequesterOf(context);
        return protection =>
        {
            if (browser(protection))
                return true;
            if (headerPasswords.Count == 0)
                return false;
            if (fromHeader.TryGetValue(protection, out bool known))
                return known;
            if (Interlocked.Increment(ref checkedLater) > MaxHeaderChecks)
                return false;
            return fromHeader.GetOrAdd(protection, _ => attempts.Check(requester, protection, headerPasswords).Right is not null);
        };
    }

    /// <summary>Until the result is disposed, what is unlocked on this flow is what <paramref name="unlocked"/> says (from <see cref="UnlocksForLater"/>).</summary>
    public IDisposable WithUnlocks(Func<Protection, bool> unlocked)
    {
        Func<Protection, bool>? before = CarriedUnlocks.Value;
        CarriedUnlocks.Value = unlocked;
        return new Ending(() => CarriedUnlocks.Value = before);
    }

    /// <summary>
    /// The unlocks of the request that is being answered, for work of it that may outlast it: as in the request until
    /// <paramref name="isAnswered"/> says that it was answered, and from then on as in <see cref="UnlocksForLater"/>. Asked inside the request;
    /// the result carries them on the flow it is called in, until what it returns is disposed.
    /// </summary>
    public Func<IDisposable> CarryBeyondRequest(Func<bool> isAnswered)
    {
        if (accessor.HttpContext is not { } context)
            return () => WithUnlocks(_ => false);
        Func<Protection, bool> later = UnlocksForLater();
        Action<Protection> unlockLater = unlocks.UnlockForLater(context);
        return () =>
        {
            IDisposable carried = WithUnlocks(protection =>
            {
                try
                {
                    return isAnswered() ? later(protection) : IsUnlocked(context, protection);
                }
                catch (ObjectDisposedException)
                {
                    // (Answered and ended just after it was asked)
                    return later(protection);
                }
            });
            CarriedUnlocking.Value = protection =>
            {
                if (isAnswered())
                    unlockLater(protection);
                else
                    unlocks.Unlock(context, protection);
            };
            return new Ending(() =>
            {
                CarriedUnlocking.Value = null;
                carried.Dispose();
            });
        };
    }

    public bool IsUnlocked(HttpContext context, Protection protection)
        => unlocks.IsUnlocked(context, protection) || BringsPasswordOf(context, protection);

    /// <summary>
    /// An entry with a password moved (or was copied, renamed): if the browser of the request had it unlocked where it was, it has it unlocked
    /// where it is now too, instead of being asked again right after.
    /// </summary>
    public void Moved(Protection from, string toPhysicalPath)
    {
        if (!IsUnlocked(from))
            return;
        Protection moved = new(Path.TrimEndingDirectorySeparator(Path.GetFullPath(toPhysicalPath)), from.Hash);
        if (CarriedUnlocking.Value is { } unlockCarried)
            unlockCarried(moved);
        else if (accessor.HttpContext is { } context)
            unlocks.Unlock(context, moved);
    }

    /// <summary>
    /// What is in the directory (physical) is in another one now, for as long as the app runs: what the browser of the request had unlocked there
    /// stays so.
    /// </summary>
    public void TreeMoved(string from, string to)
    {
        if (accessor.HttpContext is { } context)
            unlocks.TreeMoved(context, from, to);
    }

    /// <summary>
    /// How long the request has to wait before a password it brought along in the header can be checked, if one couldn't be because of too
    /// many wrong ones; null otherwise.
    /// </summary>
    public TimeSpan? WaitForHeaderPassword(HttpContext context)
        => context.Items[typeof(HeaderChecks)] is HeaderChecks checks ? checks.Wait : null;

    /// <summary>
    /// Whether one of the passwords in the header is that of the protection. Each protection is checked once per request, and every wrong one
    /// counts towards the wait (<see cref="PasswordAttempts"/>), as if it was typed into the dialog.
    /// </summary>
    private bool BringsPasswordOf(HttpContext context, Protection protection)
    {
        List<string> passwords = HeaderPasswordsOf(context);
        if (passwords.Count == 0)
            return false;

        if (context.Items[typeof(HeaderChecks)] is not HeaderChecks checks)
            context.Items[typeof(HeaderChecks)] = checks = new HeaderChecks();
        if (checks.Results.TryGetValue(protection, out bool known))
            return known;
        if (checks.Count >= MaxHeaderChecks)
            return false;

        checks.Count++;
        // Each wrong one counts, so those that were right for another entry come last: a request that brings several mostly needs each once
        PasswordAttempts.Result result = attempts.Check(PasswordAttempts.RequesterOf(context), protection,
            passwords.OrderBy(checks.Right.Contains));
        if (result.Wait is { } wait)
            checks.Wait = wait;
        checks.Results[protection] = result.Right is not null;
        if (result.Right is null)
            return false;
        _ = checks.Right.Add(result.Right);
        foreach (IPasswordWitness witness in witnesses ?? [])
            witness.Verified(protection, result.Right);
        return true;
    }

    /// <summary>
    /// The passwords in the header. Each is base64 of its UTF-8 bytes, as in Basic authentication: a header can't carry other characters
    /// reliably. (Base64 has no commas, so values that were joined into one on the way are split again.) What isn't base64 of UTF-8 is left out.
    /// </summary>
    private static List<string> HeaderPasswordsOf(HttpContext context)
    {
        List<string> passwords = [];
        UTF8Encoding strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        foreach (string? value in context.Request.Headers[HeaderName])
            foreach (string part in (value ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (passwords.Count >= MaxHeaderChecks)
                    return passwords;
                // (Longer than the longest password can be, encoded: not decoded at all)
                if (part.Length > 4 * PasswordHashing.MaxBytes)
                    continue;
                byte[] bytes = new byte[part.Length];
                if (!Convert.TryFromBase64String(part, bytes, out int length))
                    continue;
                try
                {
                    passwords.Add(strict.GetString(bytes, 0, length));
                }
                catch (DecoderFallbackException) { }
            }
        return passwords;
    }

    private sealed class Ending(Action end) : IDisposable
    {
        private bool _ended;

        public void Dispose()
        {
            if (!_ended)
                end();
            _ended = true;
        }
    }
}
