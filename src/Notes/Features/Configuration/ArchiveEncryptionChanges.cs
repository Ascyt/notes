using System.Security.Claims;
using Notes.Features.Passwords;
using Notes.Features.ZippedFolders;

namespace Notes.Features.Configuration;

/// <summary>What saving a folder's configuration does about encrypted archives (see <see cref="ArchiveEncryptionChanges"/>).</summary>
/// <param name="Refusal">Why it can't be saved (with <paramref name="Status"/>), or null.</param>
/// <param name="KeptHash">The hash that the typed <c>password</c> is saved as, if it is the one the folder has already: not a new one.</param>
/// <param name="NewPassword">The password the archives are encrypted with from now on, kept in memory once it is saved.</param>
/// <param name="Reencrypt">Whether the archives are zipped again, encrypted, right away.</param>
/// <param name="ForgetPassword">Whether the password is forgotten once it is saved (nothing needs it any more).</param>
public sealed record EncryptionChange(string? Refusal = null, int Status = 0, string? KeptHash = null, string? NewPassword = null,
    bool Reencrypt = false, bool ForgetPassword = false)
{
    public static EncryptionChange None { get; } = new();
}

/// <summary>
/// Encryption of archives, when a folder's configuration is saved (<c>"archive": { "encrypted": true }</c>; for an <c>onLowestLevel</c> folder,
/// of the folders it archives, with its password):
/// <list type="bullet">
/// <item>On: the password has to be known, typed into the configuration or known since the folder was unlocked. The archives are zipped
/// again, encrypted, right away. One that is encrypted already (put there from a backup, say) is taken as it is, if the password opens it.</item>
/// <item>Off (or archiving off): the password has to be typed into the configuration, and must be the folder's. The encrypted archives are
/// unzipped with it, and it is saved as the hash it had.</item>
/// <item>A new password (typed) while it is on: the archives encrypted with the old one (known: changing it needs the folder unlocked) are
/// unzipped first, and zipped with the new one from then on. The same password typed again changes nothing.</item>
/// </list>
/// Nothing is saved over an archive that couldn't be opened afterwards: one encrypted with another password, or while encryption is off.
/// See docs/development/storage-operations.md (Passwords and existing archives).
/// </summary>
public sealed class ArchiveEncryptionChanges(ArchiveEncryption encryption, FolderPasswords folderPasswords, ArchivePasswords passwords,
    ConfigForUsers forUsers, ConfigTexts texts)
{
    /// <param name="user">Who saves it: a refusal only names folders they may know of.</param>
    public async Task<EncryptionChange> BeforeSaveAsync(ClaimsPrincipal user, string folderPath, FolderConfig? before, FolderConfig sent, string sentText)
    {
        bool was = before?.OwnArchive is { Enabled: true, Encrypted: true };
        bool will = sent.OwnArchive is { Enabled: true, Encrypted: true };
        string? typed = ConfigText.FolderPassword(sentText);
        // The password it has already, typed again: it keeps its hash
        string? keptHash = typed is not null && before?.PasswordHash is { } hash && PasswordHashing.Verify(typed, hash) ? hash : null;

        if (was && !will)
        {
            // Proving it is known is what turning it off asks: whoever only manages the configuration must not get around it
            if (typed is null || before!.PasswordHash is null)
                return Refused(StatusCodes.Status400BadRequest, texts.EncryptionOffNeedsPassword);
            if (keptHash is null)
                return Refused(StatusCodes.Status400BadRequest, texts.EncryptionOffWrongPassword);
            List<string> unopened = await Task.Run(() => NotOpenedBy(typed, encryption.ZippedFoldersOf(folderPath, before.OwnArchive)));
            if (unopened.Count > 0)
                return Refused(StatusCodes.Status400BadRequest, texts.ArchivesWithAnotherPassword(forUsers.Named(user, unopened)));
            passwords.Remember(folderPath, typed, keptHash);
            if (!await encryption.UnzipEncryptedAsync(folderPath))
                return Refused(StatusCodes.Status409Conflict, texts.CantUnzipEncryptedNow);
            return new EncryptionChange(KeptHash: keptHash, ForgetPassword: true);
        }

        if (!will)
        {
            // Archived without encryption from now on: an encrypted archive that is there could never be opened
            if (sent.OwnArchive is { Enabled: true } && !Equals(before?.OwnArchive, sent.OwnArchive)
                && encryption.ZippedFoldersOf(folderPath, sent.OwnArchive).Where(folderPasswords.IsArchiveEncrypted).ToList() is { Count: > 0 } encrypted)
                return Refused(StatusCodes.Status400BadRequest, texts.ArchivesAreEncrypted(forUsers.Named(user, encrypted)));
            return new EncryptionChange(KeptHash: keptHash);
        }

        string? password = typed ?? (was ? null : passwords.PasswordOf(folderPath));
        if (password is null)
            return was ? EncryptionChange.None : Refused(StatusCodes.Status400BadRequest, texts.EncryptionOnNeedsPassword);

        // The archives that this password is to open from now on, but for those it was right for before
        List<string> had = was ? encryption.ZippedFoldersOf(folderPath, before!.OwnArchive) : [];
        IEnumerable<string> toOpen = encryption.ZippedFoldersOf(folderPath, sent.OwnArchive);
        if (was && keptHash is not null)
            toOpen = toOpen.Except(had, StringComparer.OrdinalIgnoreCase);
        List<string> notOpened = await Task.Run(() => NotOpenedBy(password, toOpen));

        if (!was || keptHash is not null)
            return notOpened.Count > 0
                ? Refused(StatusCodes.Status400BadRequest, texts.ArchivesWithAnotherPassword(forUsers.Named(user, notOpened)))
                : new EncryptionChange(KeptHash: keptHash, NewPassword: password, Reencrypt: !was);

        // A new password: the others can only be opened with the old one. Unzipped with it now, zipped with the new one later
        if (notOpened.Count > 0)
        {
            if (passwords.PasswordOf(folderPath) is not { } old)
                return Refused(StatusCodes.Status409Conflict, texts.UnlockBeforePasswordChange);
            List<string> neither = await Task.Run(() => NotOpenedBy(old, notOpened));
            if (neither.Count > 0)
                return Refused(StatusCodes.Status400BadRequest, texts.ArchivesWithAnotherPassword(forUsers.Named(user, neither)));
        }
        if (!await encryption.UnzipEncryptedAsync(folderPath, keepsZipped: folder => folderPasswords.ArchiveOpensWith(folder, password)))
            return Refused(StatusCodes.Status409Conflict, texts.CantUnzipEncryptedNow);
        return new EncryptionChange(NewPassword: password);
    }

    /// <summary>Once the configuration is saved (with <paramref name="savedHash"/>, the folder's password hash as it is now).</summary>
    public void AfterSave(string folderPath, EncryptionChange change, string? savedHash)
    {
        if (change.NewPassword is { } password && savedHash is not null)
            passwords.Remember(folderPath, password, savedHash);
        if (change.Reencrypt)
            encryption.ReencryptInBackground(folderPath);
        if (change.ForgetPassword)
            passwords.Forget(folderPath);
    }

    /// <summary>Those whose archive is encrypted and doesn't open with the password. (Deriving the key takes a moment for each.)</summary>
    private List<string> NotOpenedBy(string password, IEnumerable<string> folders)
        => [.. folders.Where(folder => !folderPasswords.ArchiveOpensWith(folder, password))];


    private static EncryptionChange Refused(int status, string why) => new(Refusal: why, Status: status);
}
