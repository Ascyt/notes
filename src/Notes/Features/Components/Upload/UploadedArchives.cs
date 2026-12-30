using Notes.Features.Components.Archive;
using Notes.Features.Helpers;
using Notes.Features.OwnFiles;
using Notes.Features.ZippedFolders;

namespace Notes.Features.Components.Upload;

/// <summary>
/// Unzips an uploaded archive (.zip or .7z) into a folder that isn't anywhere yet (the staging folder), checking what is in it as an upload
/// is checked: every name as a new name, no more than <see cref="LimitsConfig.MaxUnzippedBytes"/> written (what the archive says about its
/// sizes isn't trusted) and <see cref="LimitsConfig.MaxUnzippedEntries"/> entries, nothing that leads out of it.
/// </summary>
public static class UploadedArchives
{
    /// <summary>The format of the archive by its name, or null if it is none that can be unzipped.</summary>
    public static ArchiveFormat? FormatOf(string name)
        => Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".zip" => ArchiveFormat.Zip,
            ".7z" => ArchiveFormat.SevenZip,
            _ => null
        };

    /// <summary>
    /// Why it can't be unzipped before it is even tried, or null if it can be tried: one that is encrypted isn't unzipped here (who has its
    /// password unzips it themselves), and one that can't be read at all is damaged (or, a 7z, may have its index encrypted as well).
    /// </summary>
    public static string? WhyNotUnzippable(string archivePath, ArchiveFormat format, string name, UploadTexts texts)
        => ArchiveReading.IsEncryptedIfReadable(archivePath, format) switch
        {
            true => texts.ArchiveEncrypted(name),
            false => null,
            null => format == ArchiveFormat.SevenZip ? texts.ArchiveDamagedOrEncrypted(name) : texts.ArchiveDamaged(name)
        };

    /// <summary>
    /// How large its files say they are, unpacked, and how many entries it has, for telling how far unzipping it got (0 if it can't tell).
    /// </summary>
    public static (int Entries, long Bytes) DeclaredSize(string archivePath, ArchiveFormat format)
    {
        try
        {
            return ArchiveReading.DeclaredSize(archivePath, format, password: null);
        }
        catch (ArchiveUnreadableException)
        {
            return (0, 0);
        }
    }

    /// <summary>
    /// What in the staging folder becomes the new folder: the one folder that is all the archive holds (photos.zip with only photos/ in it),
    /// or the staging folder itself.
    /// </summary>
    public static string ContentsOf(string staging)
    {
        string[] entries = Directory.GetFileSystemEntries(staging);
        return entries.Length == 1 && Directory.Exists(entries[0]) ? entries[0] : staging;
    }

    /// <summary>
    /// Whether an entry of the archive (its path, by its parts) is left out whatever was chosen: what can't be an entry anywhere (the archive of
    /// an archived folder, the app's data folder), which a download by an admin may hold.
    /// </summary>
    public static bool IsLeftOut(IReadOnlyList<string> parts, bool isFile)
        => parts.Any(part => part == PathService.ReservedName || ArchivedFolder.IsArchiveFileName(part))
           || parts.Take(isFile ? parts.Count - 1 : parts.Count).Any(OwnFile.IsOwnFile);

    /// <summary>
    /// Unzips it into <paramref name="staging"/> (which must not be there yet). Returns how many entries were left out. Throws an
    /// <see cref="UploadRefusedException"/> for what it holds that can't be uploaded, and an <see cref="ArchiveUnreadableException"/> if it
    /// can't be read (damaged).
    /// </summary>
    /// <param name="work">Told the bytes written and the entries gone through. Stops it, also in the middle of a file.</param>
    /// <param name="chosen">
    /// Which of the app's own files come in (unchecked: see <see cref="IncomingOwnFiles.Prepare"/>). The others are left out without counting
    /// them, as was chosen. Null where nothing was: only <see cref="IncomingOwnFiles.Unasked"/> do, and the others count.
    /// </param>
    public static int Extract(string archivePath, ArchiveFormat format, string staging, string name, LimitsConfig limits,
        UploadTexts texts, NameTexts nameTexts, WorkProgress work, IReadOnlyCollection<OwnFile>? chosen = null)
    {
        _ = Directory.CreateDirectory(staging);
        string root = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
        int entries = 0;
        int leftOut = 0;
        long total = 0;
        try
        {
            ForEach();
        }
        catch (ArchiveUnreadableException e) when (e.InnerException is UploadRefusedException refused)
        {
            // (The reader takes whatever is thrown while it reads for the archive being unreadable: a refusal is what it says)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(refused);
        }
        return leftOut;

        void ForEach() => ArchiveReading.ForEachEntry(archivePath, format, password: null, (entry, contents) =>
        {
            if (++entries > limits.MaxUnzippedEntries)
                throw new UploadRefusedException(StatusCodes.Status413PayloadTooLarge, texts.TooManyEntries(limits.MaxUnzippedEntries));

            work.Add(files: 1);
            string[] parts = entry.Path.Split('/');
            if (entry.Path.Length == 0 || parts.Any(part => part is "" or "." or ".."))
                throw new UploadRefusedException(StatusCodes.Status400BadRequest, texts.ArchiveDamaged(name));
            if (IsLeftOut(parts, isFile: contents is not null))
            {
                leftOut++;
                return;
            }
            if (contents is not null && OwnFile.Of(parts[^1]) is { } kind && !(chosen ?? IncomingOwnFiles.Unasked).Contains(kind))
            {
                leftOut += chosen is null ? 1 : 0;
                return;
            }

            // Each part as a new name is (normalized as one is stored)
            List<string> names = [];
            foreach (string part in parts)
            {
                // (Only a file has this name here; spelled as the app looks for it)
                if (OwnFile.Of(part) is { } ownFile)
                {
                    names.Add(ownFile.Name);
                    continue;
                }
                if (NewNames.Check(part, out string normalized) is { } problem)
                    throw new UploadRefusedException(StatusCodes.Status400BadRequest, texts.BadEntryName(entry.Path, nameTexts.Problem(problem)));
                names.Add(normalized);
            }
            string target = Path.GetFullPath(Path.Combine([staging, .. names]));
            if (!target.StartsWith(root, StringComparison.Ordinal))
                throw new UploadRefusedException(StatusCodes.Status400BadRequest, texts.ArchiveDamaged(name));

            if (contents is null)
            {
                _ = Directory.CreateDirectory(target);
                return;
            }
            // (Twice in it, or twice but for case where the file system doesn't tell them apart: not a whole archive)
            if (Path.Exists(target))
                throw new UploadRefusedException(StatusCodes.Status400BadRequest, texts.ArchiveDamaged(name));
            _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using (FileStream file = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920))
                total += CopyAtMost(contents, file, limits.MaxUnzippedBytes - total, limits, texts, work);
            if (entry.LastWriteTimeUtc is { } time)
                File.SetLastWriteTimeUtc(target, time);
        }, work.Token);
    }

    /// <summary>Copies it, but never more than <paramref name="maxBytes"/>: more is refused. Returns how much was copied.</summary>
    private static long CopyAtMost(Stream source, Stream destination, long maxBytes, LimitsConfig limits, UploadTexts texts, WorkProgress work)
    {
        byte[] buffer = new byte[81920];
        long copied = 0;
        int read;
        while ((read = source.Read(buffer)) > 0)
        {
            work.ThrowIfCancelled();
            copied += read;
            if (copied > maxBytes)
                throw new UploadRefusedException(StatusCodes.Status413PayloadTooLarge,
                    texts.UnzippedTooLarge(ByteSizes.Format(limits.MaxUnzippedBytes)));
            destination.Write(buffer, 0, read);
            work.Add(bytes: read);
        }
        return copied;
    }
}
