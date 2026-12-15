using Notes.Features.Bridges;
using Notes.Features.Passwords;

namespace Notes.Features.ZippedFolders;

/// <summary>
/// An encrypted folder can't be zipped, unzipped or read (for a move, delete or rename) because the app doesn't know its password: see
/// <see cref="FolderPasswords"/>. Answered with the password prompt (<see cref="ArchivePasswordPrompt"/>).
/// </summary>
/// <param name="shown">What is shown as unzipped, where the address of the folder is only known with that (it is in an archive).</param>
public sealed class ArchivePasswordNeededException(Protection protection, ShownArchives? shown = null)
    : IOException($"The password of {protection.PhysicalPath} isn't known: it has to be unlocked first.")
{
    public Protection Protection { get; } = protection;

    public ShownArchives? Shown { get; } = shown;
}
