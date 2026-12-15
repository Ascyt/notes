using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Notes.Features.Components.Archive;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.ZippedFolders;

namespace Notes.Tests.Unit;

/// <summary>What encrypted archives rely on below the app: overwriting plaintext, zipping with a password, and the configuration's rules.</summary>
public sealed class ArchiveEncryptionUnitTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "notes-encryption", Guid.NewGuid().ToString("N"));

    public ArchiveEncryptionUnitTests() => _ = Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            TestDirectories.Delete(_root);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    [Fact]
    public void Overwriting_replaces_every_byte_and_keeps_the_length()
    {
        string file = Path.Combine(_root, "secret.md");
        byte[] text = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("the secret text ", 100_000)));
        File.WriteAllBytes(file, text);
        File.SetAttributes(file, FileAttributes.ReadOnly);

        Shredding.Overwrite(file, passes: 2);

        byte[] after = File.ReadAllBytes(file);
        Assert.Equal(text.Length, after.Length);
        Assert.DoesNotContain("the secret text", Encoding.UTF8.GetString(after));
    }

    [Fact]
    public async Task An_encrypted_zipping_takes_the_copy_away_and_needs_the_password_to_unzip()
    {
        ArchivedFolder folder = new(Path.Combine(_root, "notes", "foo", "_.7z"), Path.Combine(_root, "notes", "_", "temp", "unzipped", "foo"),
            Path.Combine(_root, "notes", "_", "temp", "zipping"));
        _ = Directory.CreateDirectory(Path.GetDirectoryName(folder.ArchivePath)!);
        _ = Directory.CreateDirectory(folder.UnzippedDirectory);
        await File.WriteAllTextAsync(Path.Combine(folder.UnzippedDirectory, "note.md"), "secret", TestContext.Current.CancellationToken);
        FolderArchiver archiver = new(NullLogger<FolderArchiver>.Instance, new ArchivesConfig { OverwritePasses = 1 });

        await archiver.ZipAsync(folder, new ArchiveOptions(ArchiveFormat.SevenZip, ArchiveCompression.Medium, "pässwörd"),
            WorkProgress.Unseen(TestContext.Current.CancellationToken));

        Assert.False(Directory.Exists(folder.UnzippedDirectory));
        Assert.Empty(Directory.EnumerateFiles(folder.WorkDirectory, "*", SearchOption.AllDirectories));
        await Assert.ThrowsAnyAsync<IOException>(() => archiver.UnzipAsync(folder, password: null, WorkProgress.Unseen(TestContext.Current.CancellationToken)));
        await archiver.UnzipAsync(folder, "pässwörd", WorkProgress.Unseen(TestContext.Current.CancellationToken));
        Assert.Equal("secret", await File.ReadAllTextAsync(Path.Combine(folder.UnzippedDirectory, "note.md"), TestContext.Current.CancellationToken));
    }

    /// <summary>Writes an archive of a small and a bigger file (one that can't be compressed), in the format, as the app does.</summary>
    private async Task<string> ArchiveWithAsync(ArchiveFormat format, ArchiveCompression compression, string? password)
    {
        string contents = Path.Combine(_root, "contents");
        _ = Directory.CreateDirectory(Path.Combine(contents, "deeper"));
        byte[] random = new byte[50_000];
        new Random(1).NextBytes(random);
        await File.WriteAllBytesAsync(Path.Combine(contents, "big.bin"), random, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(contents, "deeper", "small.md"), "secret", TestContext.Current.CancellationToken);
        string archive = Path.Combine(_root, ArchivedFolder.ArchiveFileName(format));
        FolderArchiver archiver = new(NullLogger<FolderArchiver>.Instance, new ArchivesConfig { OverwritePasses = 1 });
        await archiver.ZipAsync(new ArchivedFolder(archive, contents, Path.Combine(_root, "work")), new ArchiveOptions(format, compression, password),
            WorkProgress.Unseen(TestContext.Current.CancellationToken));
        return archive;
    }

    [Theory]
    [InlineData(ArchiveFormat.SevenZip, ArchiveCompression.Min)]
    [InlineData(ArchiveFormat.Zip, ArchiveCompression.Store)]
    [InlineData(ArchiveFormat.Zip, ArchiveCompression.Medium)]
    public async Task Only_the_password_of_an_encrypted_archive_opens_it(ArchiveFormat format, ArchiveCompression compression)
    {
        string archive = await ArchiveWithAsync(format, compression, "pässwörd");

        Assert.True(ArchiveReading.OpensWith(archive, format, "pässwörd"));
        // (Several, as a wrong one may by chance look right to what the format itself checks)
        Assert.All(Enumerable.Range(0, 40), i => Assert.False(ArchiveReading.OpensWith(archive, format, $"wrong {i}")));
        Assert.Equal(["big.bin", "deeper"], ArchiveReading.TopLevelNames(archive, format, "pässwörd").Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(ArchiveFormat.SevenZip)]
    [InlineData(ArchiveFormat.Zip)]
    public async Task An_archive_that_is_not_encrypted_opens_with_any_password_and_a_damaged_one_with_none(ArchiveFormat format)
    {
        string archive = await ArchiveWithAsync(format, ArchiveCompression.Medium, password: null);
        Assert.True(ArchiveReading.OpensWith(archive, format, "anything"));

        await File.WriteAllBytesAsync(archive, new byte[200], TestContext.Current.CancellationToken);
        Assert.False(ArchiveReading.OpensWith(archive, format, "anything"));
    }

    private static (Dictionary<string, string> Read, IReadOnlyList<ArchiveEntry> Entries) ReadSome(string archive, ArchiveFormat format,
        string? password, Func<string, bool> wanted)
    {
        Dictionary<string, string> read = [];
        IReadOnlyList<ArchiveEntry> entries = ArchiveReading.ReadSome(archive, format, password, entry => !entry.IsDirectory && wanted(entry.Path),
            (entry, contents) =>
            {
                // (Closes it, as whoever reads text does)
                using StreamReader reader = new(contents);
                read[entry.Path] = reader.ReadToEnd();
            }, TestContext.Current.CancellationToken);
        return (read, entries);
    }

    [Theory]
    [InlineData(ArchiveFormat.SevenZip, null)]
    [InlineData(ArchiveFormat.SevenZip, "pässwörd")]
    [InlineData(ArchiveFormat.Zip, null)]
    [InlineData(ArchiveFormat.Zip, "pässwörd")]
    public async Task Single_files_are_read_and_everything_is_listed(ArchiveFormat format, string? password)
    {
        string archive = await ArchiveWithAsync(format, ArchiveCompression.Medium, password);

        (Dictionary<string, string> read, IReadOnlyList<ArchiveEntry> entries) = ReadSome(archive, format, password, path => path == "deeper/small.md");

        Assert.Equal(new Dictionary<string, string> { ["deeper/small.md"] = "secret" }, read);
        Assert.Equal(["big.bin", "deeper/small.md"], entries.Where(entry => !entry.IsDirectory).Select(entry => entry.Path).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// A 7z that another program (bsdtar) made, with its files packed together: .config.json, a.md, deeper/.config.json and deeper/more.md.
    /// </summary>
    private const string SolidArchive = "N3q8ryccAANg12B/1wAAAAAAAAAiAAAAAAAAAFvbH1oAPYiIIjcopBlTCY2eH8BMZhSKwYJkgRPiscBkG4OGDbwrIiwr8//6f0AAAACBMweuD9C1KPyfP0dB"
        + "WNb+AmolqOiAhY/JKilG/w9UgMWe/1G1rxedenQyRzhazEiChj4Mc5ecau2X3vaYm8AtTgsPkZJArcLUTxjuHIcL1r81Xouvr5cZdTkIr++WxL35Cq7CoCXo"
        + "n18krBNSa+P6GqZ/GBwHBE9GEk/6WyGxKLpQqhel3mkKpWC6j3t6LsMtL54PkpMnoyOyF4WVKXz+ycX/iyf/+cNAABcGKwEJgKwABwsBAAEjAwEBBV0AAIAA"
        + "DIFVCgFto3foAAA=";

    [Fact]
    public async Task Also_in_a_7z_of_another_program_that_packs_its_files_together()
    {
        string archive = Path.Combine(_root, "_.7z");
        await File.WriteAllBytesAsync(archive, Convert.FromBase64String(SolidArchive), TestContext.Current.CancellationToken);

        (Dictionary<string, string> read, IReadOnlyList<ArchiveEntry> entries) =
            ReadSome(archive, ArchiveFormat.SevenZip, null, path => path.EndsWith(".config.json", StringComparison.Ordinal));

        Assert.Equal("""{"a":1}""", read[".config.json"]);
        Assert.Equal("""{"b":2}""", read["deeper/.config.json"]);
        Assert.Equal(2, read.Count);
        Assert.Equal([".config.json", "a.md", "deeper/.config.json", "deeper/more.md"],
            entries.Where(entry => !entry.IsDirectory).Select(entry => entry.Path).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_file_whose_contents_were_damaged_in_the_archive_is_not_taken_for_what_it_was()
    {
        string archive = await ArchiveWithAsync(ArchiveFormat.Zip, ArchiveCompression.Store, password: null);
        byte[] bytes = await File.ReadAllBytesAsync(archive, TestContext.Current.CancellationToken);
        int at = bytes.AsSpan().IndexOf("secret"u8);
        bytes[at] = (byte)'S';
        await File.WriteAllBytesAsync(archive, bytes, TestContext.Current.CancellationToken);

        _ = Assert.Throws<ArchiveUnreadableException>(() => ReadSome(archive, ArchiveFormat.Zip, null, path => path == "deeper/small.md"));
    }

    [Theory]
    [InlineData("""{ "perms": { "inherit": true }, "gitignore": false, "archive": { "enabled": true, "encrypted": true }, "files": [] }""", false)]
    [InlineData("""{ "perms": { "inherit": true }, "gitignore": false, "password": "typed", "archive": { "enabled": true, "encrypted": true }, "files": [] }""", true)]
    [InlineData("""{ "perms": { "inherit": true }, "gitignore": false, "password": null, "archive": { "enabled": true, "encrypted": true }, "files": [] }""", false)]
    public void Encryption_needs_a_password_of_the_folder(string text, bool isValid)
    {
        ParseResult<FolderConfig> parsed = ConfigParser.ParseFolder(text, existingFiles: null, allowsPlainPasswords: true);

        Assert.Equal(isValid, parsed.IsValid);
        if (!isValid)
            Assert.Contains(parsed.Errors, error => error.StartsWith("archive.encrypted", StringComparison.Ordinal));
    }
}
