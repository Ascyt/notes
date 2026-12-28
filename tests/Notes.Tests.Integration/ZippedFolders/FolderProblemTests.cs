using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.ZippedFolders;
using Notes.Features.ZippedFolders.Problems;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.ZippedFolders;

/// <summary>
/// Archived directories that need attention (docs/development/storage-operations.md): what the app finds that it can't explain, what is refused
/// until it is solved, who is told what, and what each way out does to the files. Nothing is ever deleted or replaced that wasn't asked for. Each
/// test has an app of its own.
/// </summary>
public sealed partial class FolderProblemTests() : PasswordTest(new NotesAppFactory()), IAsyncDisposable
{
    private const string Secret = "geheim 🔑";

    private readonly List<LiveClient> _pages = [];

    public async ValueTask DisposeAsync()
    {
        foreach (LiveClient page in _pages)
            await page.DisposeAsync();
        await App.DisposeAsync();
    }

    private ArchivedFolderRecovery ArchivedFolderRecovery => App.Services.GetRequiredService<ArchivedFolderRecovery>();
    private ArchivedFolders Archives => App.Services.GetRequiredService<ArchivedFolders>();
    private ArchivingReconciler ArchivingReconciler => App.Services.GetRequiredService<ArchivingReconciler>();
    private FolderPasswords FolderPasswords => App.Services.GetRequiredService<FolderPasswords>();
    private FolderProblemFinder FolderProblemFinder => App.Services.GetRequiredService<FolderProblemFinder>();
    private FolderZipper FolderZipper => App.Services.GetRequiredService<FolderZipper>();
    private FolderProblems Problems => App.Services.GetRequiredService<FolderProblems>();
    private string Vault => Tree.Physical("docs/vault");

    private static string ConfigOf(bool archived, bool encrypted = false, string? password = null)
    {
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = new JsonObject { ["enabled"] = archived, ["encrypted"] = encrypted };
        if (password is not null)
            config["password"] = password;
        return config.ToJsonString();
    }

    /// <summary>docs/vault archived (and so unzipped), with <c>note.md</c> in it.</summary>
    private async Task ArchivedVaultAsync(string? password = null, string path = "docs/vault")
    {
        Tree.File(path + "/note.md", "inside");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, $"/{path}?config", ConfigOf(true, password is not null, password)));
    }

    private async Task ZippedVaultAsync(string? password = null)
    {
        await ArchivedVaultAsync(password);
        Assert.True(await FolderZipper.ZipAsync(Vault));
    }

    /// <summary>An archive of a directory with the file, made by the app elsewhere.</summary>
    private async Task<byte[]> ArchiveWithAsync(string file, string text, string? password = null)
    {
        string source = "made-" + Guid.NewGuid().ToString("N")[..8];
        Tree.File($"{source}/{file}", text);
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, $"/{source}?config", ConfigOf(true, password is not null, password)));
        Assert.True(await FolderZipper.ZipAsync(Tree.Physical(source)));
        return await File.ReadAllBytesAsync(Tree.Physical($"{source}/_.7z"), Cancellation);
    }

    private Task PutAsync(string path, byte[] bytes) => File.WriteAllBytesAsync(Tree.Physical(path), bytes, Cancellation);

    private FolderProblemKind[] Kinds(string path = "docs/vault")
        => [.. FolderProblemFinder.LookForProblems(Tree.Physical(path)).Select(problem => problem.Kind)];

    private string[] OnDisk(string path = "docs/vault")
        => [.. Directory.EnumerateFileSystemEntries(Tree.Physical(path)).Select(entry => Path.GetFileName(entry)).Order(StringComparer.Ordinal)];

    /// <summary>The page, once nothing is being unzipped for it any more.</summary>
    private async Task<HttpResponseMessage> PageAsync(TestUser user, string address)
    {
        for (int tries = 0; ; tries++)
        {
            HttpResponseMessage response = await Client.GetAsync(user, address);
            if (response.StatusCode is not (HttpStatusCode.Accepted or HttpStatusCode.ServiceUnavailable) || tries == 100)
                return response;
            await Task.Delay(100, Cancellation);
        }
    }

    private async Task<string> TextOfAsync(TestUser user, string address)
    {
        HttpResponseMessage response = await PageAsync(user, address + "?download");
        await AssertStatus(HttpStatusCode.OK, response);
        return await BodyOf(response);
    }

    [GeneratedRegex("data-problem=\"(\\w+)\" data-found=\"(\\w*)\"")]
    private static partial Regex ShownProblems();

    /// <summary>What the page of the directory says it found, which the buttons send back.</summary>
    private async Task<string> FoundAsync(FolderProblemKind kind, string address = "/docs/vault", string? password = null)
    {
        HttpResponseMessage page = password is null
            ? await PageAsync(Users.Admin, address)
            : await GetWithPasswordAsync(Users.Admin, address, password);
        string html = await BodyOf(page);
        Match shown = ShownProblems().Matches(html).FirstOrDefault(match => match.Groups[1].Value == kind.ToString())
                      ?? throw new Xunit.Sdk.XunitException($"The page ({page.StatusCode}) doesn't show {kind}:\n{html}");
        return shown.Groups[2].Value;
    }

    private Task<HttpResponseMessage> SolveAsync(string way, string found, string? password = null, TestUser? user = null, string address = "/docs/vault")
        => Client.PostJsonAsync(user ?? Users.Admin, $"{address}?problem={way}", new { found, password });

    // ---- Files next to the archive

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task With_files_next_to_its_archive_it_opens_but_is_not_moved_renamed_or_deleted(bool zipped)
    {
        await ArchivedVaultAsync();
        if (zipped)
            Assert.True(await FolderZipper.ZipAsync(Vault));
        Tree.File("docs/vault/beside.md", "beside it");

        Assert.Equal("inside", await TextOfAsync(Users.Alice, "/docs/vault/note.md"));
        Assert.Equal([FolderProblemKind.FilesNextToArchive], Kinds());

        // (Itself, and what it is in)
        foreach (string address in new[] { "/docs/vault", "/docs" })
        {
            HttpResponseMessage deleted = await Client.DeleteAsync(Users.Admin, address);
            await AssertStatus(HttpStatusCode.Conflict, deleted);
            Assert.Contains("/docs/vault", await BodyOf(deleted));
            await AssertStatus(HttpStatusCode.Conflict, await Client.PostAsync(Users.Admin, address + "?rename=other", ""));
        }
        Assert.Equal("beside it", await File.ReadAllTextAsync(Tree.Physical("docs/vault/beside.md"), Cancellation));
        Assert.Equal("inside", await TextOfAsync(Users.Alice, "/docs/vault/note.md"));
        // Zipping it is no problem: what is next to it is in nothing of it
        Assert.True(await FolderZipper.ZipAsync(Vault));
        Assert.Equal([".config.json", "_.7z", "beside.md"], OnDisk());
    }

    [Fact]
    public async Task They_are_put_into_it_with_numbers_for_taken_names()
    {
        await ZippedVaultAsync();
        Tree.File("docs/vault/note.md", "another");
        Tree.File("docs/vault/deeper/more.md", "more");

        await AssertStatus(HttpStatusCode.OK, await SolveAsync("putIn", await FoundAsync(FolderProblemKind.FilesNextToArchive)));

        Assert.Empty(Kinds());
        Assert.Equal("inside", await TextOfAsync(Users.Alice, "/docs/vault/note.md"));
        Assert.Equal("another", await TextOfAsync(Users.Alice, "/docs/vault/note%20(1).md"));
        Assert.Equal("more", await TextOfAsync(Users.Alice, "/docs/vault/deeper/more.md"));
        // They go into its archive with the rest
        Assert.True(await FolderZipper.ZipAsync(Vault));
        Assert.Equal([".config.json", "_.7z"], OnDisk());
        Assert.Equal("another", await TextOfAsync(Users.Alice, "/docs/vault/note%20(1).md"));
    }

    [Fact]
    public async Task They_are_deleted_only_if_they_are_still_what_the_page_showed()
    {
        await ZippedVaultAsync();
        Tree.File("docs/vault/beside.md", "beside it");
        string found = await FoundAsync(FolderProblemKind.FilesNextToArchive);
        Tree.File("docs/vault/beside.md", "changed meanwhile");

        await AssertStatus(HttpStatusCode.Conflict, await SolveAsync("deleteFiles", found));
        Assert.Equal("changed meanwhile", await File.ReadAllTextAsync(Tree.Physical("docs/vault/beside.md"), Cancellation));

        await AssertStatus(HttpStatusCode.OK, await SolveAsync("deleteFiles", await FoundAsync(FolderProblemKind.FilesNextToArchive)));
        Assert.False(File.Exists(Tree.Physical("docs/vault/beside.md")));
        Assert.Empty(Kinds());
        Assert.Equal("inside", await TextOfAsync(Users.Alice, "/docs/vault/note.md"));
        // Then it can be deleted like any other
        await AssertStatus(HttpStatusCode.OK, await Client.DeleteAsync(Users.Admin, "/docs/vault"));
        Assert.False(Directory.Exists(Vault));
    }

    [Fact]
    public async Task Only_admins_are_told_which_files_and_may_solve_it()
    {
        await ZippedVaultAsync();
        Tree.File("docs/vault/very-secret-name.md", "beside it");

        string forReader = await BodyOf(await PageAsync(Users.Alice, "/docs/vault"));
        string forAdmin = await BodyOf(await PageAsync(Users.Admin, "/docs/vault"));

        Assert.Contains("data-problem=\"FilesNextToArchive\"", forReader);
        Assert.DoesNotContain("very-secret-name", forReader);
        Assert.DoesNotContain("data-solution", forReader);
        Assert.Contains("very-secret-name.md", forAdmin);
        Assert.Contains("data-solution=\"putIn\"", forAdmin);

        string found = await FoundAsync(FolderProblemKind.FilesNextToArchive);
        await AssertStatus(HttpStatusCode.Forbidden, await SolveAsync("putIn", found, user: Users.Alice));
        await AssertStatus(HttpStatusCode.Forbidden, await SolveAsync("deleteFiles", found, user: Users.Alice));
        await AssertStatus(HttpStatusCode.Forbidden, await Client.GetAsync(Users.Alice, "/docs/vault?problem=compare"));
        Assert.True(File.Exists(Tree.Physical("docs/vault/very-secret-name.md")));
    }

    [Fact]
    public async Task Those_it_has_already_with_the_same_contents_are_told()
    {
        await ArchivedVaultAsync();
        Tree.File("docs/vault/note.md", "inside");
        Tree.File("docs/vault/other.md", "only here");

        HttpResponseMessage response = await Client.GetAsync(Users.Admin, "/docs/vault?problem=compare");

        await AssertStatus(HttpStatusCode.OK, response);
        Assert.Equal("""{"same":["note.md"]}""", await BodyOf(response));
    }

    [Fact]
    public async Task The_listing_and_the_breadcrumb_mark_it_until_it_is_solved()
    {
        await ZippedVaultAsync();
        Tree.File("docs/vault/beside.md", "beside it");
        Assert.DoesNotContain("data-problem-mark", await BodyOf(await PageAsync(Users.Alice, "/docs")));
        FolderProblemFinder.LookForProblemsEverywhere();

        Assert.Contains("data-problem-mark", await BodyOf(await PageAsync(Users.Alice, "/docs")));
        Assert.Contains("data-problem-mark", await BodyOf(await PageAsync(Users.Alice, "/docs/vault/note.md")));

        File.Delete(Tree.Physical("docs/vault/beside.md"));
        FolderProblemFinder.LookForProblemsEverywhere();
        Assert.DoesNotContain("data-problem-mark", await BodyOf(await PageAsync(Users.Alice, "/docs")));
    }

    // ---- An archive that isn't turned on

    [Fact]
    public async Task An_archive_besides_other_entries_is_neither_unzipped_nor_deleted_by_itself()
    {
        byte[] archive = await ArchiveWithAsync("old.md", "from the archive");
        Tree.File("docs/mixed/other.md", "beside it");
        await PutAsync("docs/mixed/_.7z", archive);

        await ArchivingReconciler.ReconcileEverywhereAsync();

        Assert.Equal([FolderProblemKind.ArchiveNotTurnedOn], Kinds("docs/mixed"));
        Assert.Equal(archive, await File.ReadAllBytesAsync(Tree.Physical("docs/mixed/_.7z"), Cancellation));
        Assert.Equal("beside it", await TextOfAsync(Users.Alice, "/docs/mixed/other.md"));
        await AssertStatus(HttpStatusCode.Conflict, await Client.DeleteAsync(Users.Admin, "/docs/mixed"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Secret)]
    public async Task It_is_unzipped_next_to_the_other_entries(string? password)
    {
        byte[] archive = await ArchiveWithAsync("other.md", "from the archive", password);
        Tree.File("docs/mixed/other.md", "beside it");
        await PutAsync("docs/mixed/_.7z", archive);
        string found = await FoundAsync(FolderProblemKind.ArchiveNotTurnedOn, "/docs/mixed");

        if (password is not null)
        {
            await AssertStatus(HttpStatusCode.BadRequest, await SolveAsync("unzipHere", found, address: "/docs/mixed"));
            await AssertStatus(HttpStatusCode.BadRequest, await SolveAsync("unzipHere", found, "wrong", address: "/docs/mixed"));
            Assert.True(File.Exists(Tree.Physical("docs/mixed/_.7z")));
        }
        await AssertStatus(HttpStatusCode.OK, await SolveAsync("unzipHere", found, password, address: "/docs/mixed"));

        Assert.Empty(Kinds("docs/mixed"));
        Assert.DoesNotContain("_.7z", OnDisk("docs/mixed"));
        Assert.Equal("beside it", await TextOfAsync(Users.Alice, "/docs/mixed/other.md"));
        Assert.Equal("from the archive", await TextOfAsync(Users.Alice, "/docs/mixed/other%20(1).md"));
    }

    [Fact]
    public async Task Archiving_is_turned_on_for_it_and_the_others_are_next_to_it_then()
    {
        byte[] archive = await ArchiveWithAsync("old.md", "from the archive");
        Tree.File("docs/mixed/other.md", "beside it");
        await PutAsync("docs/mixed/_.7z", archive);

        await AssertStatus(HttpStatusCode.OK, await SolveAsync("turnOn", await FoundAsync(FolderProblemKind.ArchiveNotTurnedOn, "/docs/mixed"),
            address: "/docs/mixed"));

        Assert.Equal([FolderProblemKind.FilesNextToArchive], Kinds("docs/mixed"));
        Assert.Equal("from the archive", await TextOfAsync(Users.Alice, "/docs/mixed/old.md"));
        Assert.Equal("beside it", await File.ReadAllTextAsync(Tree.Physical("docs/mixed/other.md"), Cancellation));
    }

    [Fact]
    public async Task Only_the_archive_is_deleted_if_that_is_chosen()
    {
        byte[] archive = await ArchiveWithAsync("old.md", "from the archive");
        Tree.File("docs/mixed/other.md", "beside it");
        await PutAsync("docs/mixed/_.7z", archive);

        await AssertStatus(HttpStatusCode.OK, await SolveAsync("deleteArchive", await FoundAsync(FolderProblemKind.ArchiveNotTurnedOn, "/docs/mixed"),
            address: "/docs/mixed"));

        Assert.Empty(Kinds("docs/mixed"));
        Assert.False(File.Exists(Tree.Physical("docs/mixed/_.7z")));
        Assert.Equal("beside it", await TextOfAsync(Users.Alice, "/docs/mixed/other.md"));
    }

    // ---- Archives that can't be opened

    [Fact]
    public async Task A_damaged_archive_shows_only_that_and_opens_once_it_was_put_back()
    {
        await ZippedVaultAsync();
        byte[] good = await File.ReadAllBytesAsync(Tree.Physical("docs/vault/_.7z"), Cancellation);
        byte[] bad = [.. good];
        for (int i = 0; i < 20; i++)
            bad[^(i + 1)] ^= 0xFF;
        await PutAsync("docs/vault/_.7z", bad);

        HttpResponseMessage page = await PageAsync(Users.Admin, "/docs/vault");
        string html = await BodyOf(page);
        await AssertStatus(HttpStatusCode.Conflict, page);
        Assert.Contains("data-problem=\"UnreadableArchive\"", html);
        await AssertStatus(HttpStatusCode.Conflict, await PageAsync(Users.Alice, "/docs/vault/note.md?download"));
        await AssertStatus(HttpStatusCode.Conflict, await Client.PostAsync(Users.Admin, "/docs/vault?rename=other", ""));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Admin, "/docs/vault?config"));
        // (Deleting what nobody can look into is for admins)
        await AssertStatus(HttpStatusCode.Conflict, await Client.DeleteAsync(Users.Alice, "/docs/vault"));
        Assert.Equal(bad, await File.ReadAllBytesAsync(Tree.Physical("docs/vault/_.7z"), Cancellation));

        await PutAsync("docs/vault/_.7z", good);
        Assert.Equal("inside", await TextOfAsync(Users.Alice, "/docs/vault/note.md"));
        Assert.Empty(Kinds());
    }

    [Fact]
    public async Task A_directory_with_a_damaged_archive_is_deleted_by_an_admin()
    {
        await ZippedVaultAsync();
        await PutAsync("docs/vault/_.7z", [1, 2, 3]);

        await AssertStatus(HttpStatusCode.OK, await SolveAsync("deleteDirectory", await FoundAsync(FolderProblemKind.UnreadableArchive)));

        Assert.False(Directory.Exists(Vault));
        Assert.Empty(Problems.All);
    }

    [Fact]
    public async Task So_is_the_directory_around_it_but_by_nobody_else()
    {
        await ArchivedVaultAsync(path: "docs/around/vault");
        Assert.True(await FolderZipper.ZipAsync(Tree.Physical("docs/around/vault")));
        await PutAsync("docs/around/vault/_.7z", [1, 2, 3]);
        await AssertStatus(HttpStatusCode.Conflict, await PageAsync(Users.Alice, "/docs/around/vault"));

        await AssertStatus(HttpStatusCode.Conflict, await Client.DeleteAsync(Users.Alice, "/docs/around"));
        Assert.True(File.Exists(Tree.Physical("docs/around/vault/_.7z")));

        await AssertStatus(HttpStatusCode.OK, await Client.DeleteAsync(Users.Admin, "/docs/around"));
        Assert.False(Directory.Exists(Tree.Physical("docs/around")));
        Assert.Empty(Problems.All);
    }

    [Fact]
    public async Task An_archive_with_another_password_is_opened_with_that_one_and_zipped_with_the_directorys()
    {
        await ZippedVaultAsync(Secret);
        await PutAsync("docs/vault/_.7z", await ArchiveWithAsync("old.md", "from a backup", "the old one"));

        string found = await FoundAsync(FolderProblemKind.WrongPassword, password: Secret);
        await AssertStatus(HttpStatusCode.Conflict, await WithPasswordAsync(Users.Admin, HttpMethod.Delete, "/docs/vault", Secret));
        await AssertStatus(HttpStatusCode.BadRequest, await SolveWithPasswordAsync("openWithPassword", found, "neither"));
        await AssertStatus(HttpStatusCode.OK, await SolveWithPasswordAsync("openWithPassword", found, "the old one"));

        await WaitUntil(() => Archives.MountedAt(Vault) is not null);
        // (Looked at once it is mounted)
        await WaitUntil(() => !Kinds().Any());
        Assert.True(await FolderZipper.ZipAsync(Vault));
        Assert.True(FolderPasswords.ArchiveOpensWith(Vault, Secret));
        Assert.False(FolderPasswords.ArchiveOpensWith(Vault, "the old one"));
    }

    private Task<HttpResponseMessage> SolveWithPasswordAsync(string way, string found, string archivePassword)
        => WithPasswordAsync(Users.Admin, HttpMethod.Post, $"/docs/vault?problem={way}", Secret,
            JsonContent.Create(new { found, password = archivePassword }));

    private static async Task WaitUntil(Func<bool> isSo)
    {
        DateTime end = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (!isSo())
        {
            Assert.True(DateTime.UtcNow < end, "It didn't happen within 30 s.");
            await Task.Delay(20, Cancellation);
        }
    }

    // ---- An archive that was changed while it was unzipped, and a copy that is gone

    [Theory]
    [InlineData("_.7z")]
    [InlineData("_.zip")]
    public async Task An_archive_put_there_while_it_is_unzipped_is_never_replaced_by_itself(string name)
    {
        byte[] other = await ArchiveWithAsync("old.md", "from a backup");
        await ZippedVaultAsync();
        Assert.Equal("inside", await TextOfAsync(Users.Alice, "/docs/vault/note.md"));
        await PutAsync("docs/vault/" + name, other);

        Assert.False(await FolderZipper.ZipAsync(Vault));
        App.Time.Advance(TimeSpan.FromHours(5));
        Assert.Equal(0, await FolderZipper.ZipIdleAsync());

        Assert.Equal([FolderProblemKind.ArchiveChanged], Kinds());
        Assert.Equal(other, await File.ReadAllBytesAsync(Tree.Physical("docs/vault/" + name), Cancellation));
        Assert.Equal("inside", await TextOfAsync(Users.Alice, "/docs/vault/note.md"));
        await AssertStatus(HttpStatusCode.Conflict, await Client.DeleteAsync(Users.Admin, "/docs/vault"));
        await AssertStatus(HttpStatusCode.Conflict, await Client.PostAsync(Users.Admin, "/docs/vault?config", ConfigOf(false)));
        // Nor is it forgotten when the app starts again
        App.Services.GetRequiredService<Notes.Features.Bridges.EntryLocations>().UnmountArchive(Archives.MountedAt(Vault)!);
        Problems.Set(Vault, []);
        await ArchivedFolderRecovery.RecoverAsync();
        Assert.Equal([FolderProblemKind.ArchiveChanged], Kinds());
        Assert.Equal(other, await File.ReadAllBytesAsync(Tree.Physical("docs/vault/" + name), Cancellation));
        Assert.Equal("inside", await TextOfAsync(Users.Alice, "/docs/vault/note.md"));
    }

    [Fact]
    public async Task The_unzipped_copy_is_kept_if_that_is_chosen()
    {
        byte[] other = await ArchiveWithAsync("old.md", "from a backup");
        await ZippedVaultAsync();
        _ = await TextOfAsync(Users.Alice, "/docs/vault/note.md");
        await PutAsync("docs/vault/_.7z", other);

        await AssertStatus(HttpStatusCode.OK, await SolveAsync("keepCopy", await FoundAsync(FolderProblemKind.ArchiveChanged)));

        Assert.Empty(Kinds());
        Assert.True(await FolderZipper.ZipAsync(Vault));
        Assert.Equal("inside", await TextOfAsync(Users.Alice, "/docs/vault/note.md"));
        await AssertStatus(HttpStatusCode.NotFound, await PageAsync(Users.Alice, "/docs/vault/old.md?download"));
    }

    [Theory]
    [InlineData("_.7z")]
    [InlineData("_.zip")]
    public async Task The_archive_is_kept_if_that_is_chosen(string name)
    {
        byte[] other = await ArchiveWithAsync("old.md", "from a backup");
        await ZippedVaultAsync();
        _ = await TextOfAsync(Users.Alice, "/docs/vault/note.md");
        if (name == "_.zip")
        {
            using MemoryStream zip = new();
            using (System.IO.Compression.ZipArchive writer = new(zip, System.IO.Compression.ZipArchiveMode.Create))
            using (StreamWriter entry = new(writer.CreateEntry("old.md").Open()))
                entry.Write("from a backup");
            other = zip.ToArray();
        }
        await PutAsync("docs/vault/" + name, other);

        await AssertStatus(HttpStatusCode.OK, await SolveAsync("keepArchive", await FoundAsync(FolderProblemKind.ArchiveChanged)));

        // (The archive that the copy was unzipped from went with it)
        Assert.Equal([".config.json", name], OnDisk());
        Assert.Equal("from a backup", await TextOfAsync(Users.Alice, "/docs/vault/old.md"));
        await AssertStatus(HttpStatusCode.NotFound, await PageAsync(Users.Alice, "/docs/vault/note.md?download"));
        Assert.Empty(Kinds());
    }

    [Fact]
    public async Task The_archive_is_not_kept_if_it_can_not_be_opened()
    {
        await ZippedVaultAsync();
        _ = await TextOfAsync(Users.Alice, "/docs/vault/note.md");
        await PutAsync("docs/vault/_.7z", [1, 2, 3]);

        await AssertStatus(HttpStatusCode.Conflict, await SolveAsync("keepArchive", await FoundAsync(FolderProblemKind.ArchiveChanged)));

        Assert.Equal("inside", await TextOfAsync(Users.Alice, "/docs/vault/note.md"));
    }

    [Fact]
    public async Task Once_its_copy_is_gone_the_archive_counts_again()
    {
        await ZippedVaultAsync();
        _ = await TextOfAsync(Users.Alice, "/docs/vault/note.md");
        Directory.Delete(Archives.MountedAt(Vault)!.PhysicalPath, recursive: true);

        Assert.Equal("inside", await TextOfAsync(Users.Alice, "/docs/vault/note.md"));
        Assert.Equal([FolderProblemKind.CopyGone], Kinds());
        await AssertStatus(HttpStatusCode.OK, await SolveAsync("confirm", await FoundAsync(FolderProblemKind.CopyGone)));
        Assert.Empty(Kinds());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_empty_directory_in_place_of_its_copy_never_replaces_the_archive(bool restarts)
    {
        await ZippedVaultAsync();
        byte[] archive = await File.ReadAllBytesAsync(Tree.Physical("docs/vault/_.7z"), Cancellation);
        _ = await TextOfAsync(Users.Alice, "/docs/vault/note.md");
        string copy = Archives.MountedAt(Vault)!.PhysicalPath;
        if (restarts)
            App.Services.GetRequiredService<Notes.Features.Bridges.EntryLocations>().UnmountArchive(Archives.MountedAt(Vault)!);
        Directory.Delete(copy, recursive: true);
        // (As the history makes it anew)
        _ = Directory.CreateDirectory(Path.Combine(copy, "_", "history"));

        if (restarts)
            await ArchivedFolderRecovery.RecoverAsync();
        else
        {
            App.Time.Advance(TimeSpan.FromHours(5));
            _ = await FolderZipper.ZipIdleAsync();
        }

        Assert.Equal(archive, await File.ReadAllBytesAsync(Tree.Physical("docs/vault/_.7z"), Cancellation));
        Assert.Equal([FolderProblemKind.CopyGone], Kinds());
        Assert.Equal("inside", await TextOfAsync(Users.Alice, "/docs/vault/note.md"));
    }

    [Fact]
    public async Task A_copy_that_lost_its_record_is_not_zipped_over_the_archive_without_asking()
    {
        await ZippedVaultAsync();
        byte[] archive = await File.ReadAllBytesAsync(Tree.Physical("docs/vault/_.7z"), Cancellation);
        _ = await TextOfAsync(Users.Alice, "/docs/vault/note.md");
        string copy = Archives.MountedAt(Vault)!.PhysicalPath;
        Directory.Delete(Path.Combine(copy, "_", "temp"), recursive: true);

        Assert.False(await FolderZipper.ZipAsync(Vault));

        Assert.Equal(archive, await File.ReadAllBytesAsync(Tree.Physical("docs/vault/_.7z"), Cancellation));
        Assert.Equal([FolderProblemKind.ArchiveChanged], Kinds());
        await AssertStatus(HttpStatusCode.OK, await SolveAsync("keepCopy", await FoundAsync(FolderProblemKind.ArchiveChanged)));
        Assert.True(await FolderZipper.ZipAsync(Vault));
        Assert.Equal("inside", await TextOfAsync(Users.Alice, "/docs/vault/note.md"));
    }

    [Fact]
    public async Task One_that_was_emptied_on_the_site_is_zipped_empty()
    {
        await ZippedVaultAsync();
        _ = await TextOfAsync(Users.Alice, "/docs/vault/note.md");
        await AssertStatus(HttpStatusCode.OK, await Client.DeleteAsync(Users.Alice, "/docs/vault/note.md"));

        Assert.True(await FolderZipper.ZipAsync(Vault));

        Assert.Empty(Kinds());
        await AssertStatus(HttpStatusCode.NotFound, await PageAsync(Users.Alice, "/docs/vault/note.md?download"));
    }

    // ---- What solves itself, or needs its password

    [Fact]
    public async Task One_that_waits_for_its_password_says_so_until_it_is_unlocked()
    {
        await ArchivedVaultAsync(Secret);
        App.Services.GetRequiredService<ArchivePasswords>().Forget(Vault);
        App.Time.Advance(TimeSpan.FromHours(5));
        Assert.Equal(0, await FolderZipper.ZipIdleAsync());

        Assert.Equal([FolderProblemKind.NeedsPassword], Problems.All.Select(found => found.Problem.Kind));

        _ = await GetWithPasswordAsync(Users.Alice, "/docs/vault", Secret);
        App.Time.Advance(TimeSpan.FromHours(5));
        Assert.Equal(1, await FolderZipper.ZipIdleAsync());
        Assert.Empty(Problems.All);
    }

    // ---- What is told

    [Fact]
    public async Task Who_may_not_read_it_is_told_nothing()
    {
        Tree.File("docs/closed/note.md", "inside");
        Tree.Perms("docs/closed", Cfg.PermsText(Cfg.Perms(inherit: false)));
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = new JsonObject { ["enabled"] = true };
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/closed?config", config.ToJsonString()));
        Assert.True(await FolderZipper.ZipAsync(Tree.Physical("docs/closed")));
        List<LiveClient> pages = [];
        foreach (TestUser user in new[] { Users.Alice, Users.Admin })
            pages.Add(await LiveClient.ConnectAsync(App, user, [ProblemNotifications.MessageName, ProblemLiveUpdates.MessageName], Cancellation,
                entryPath: "docs"));
        _pages.AddRange(pages);
        Tree.File("docs/closed/beside.md", "beside it");

        FolderProblemFinder.LookForProblemsEverywhere();
        await WaitUntil(() => pages[1].AllOf(ProblemNotifications.MessageName).Count == 1);
        await Task.Delay(300, Cancellation);

        Assert.Empty(pages[0].AllOf(ProblemNotifications.MessageName));
        Assert.All(pages[0].AllOf(ProblemLiveUpdates.MessageName), list => Assert.Equal(0, list.GetArrayLength()));
        Assert.DoesNotContain("data-problem-mark", await BodyOf(await PageAsync(Users.Alice, "/docs")));
        Assert.Contains("data-problem-mark", await BodyOf(await PageAsync(Users.Admin, "/docs")));
        await AssertStatus(HttpStatusCode.Forbidden, await SolveAsync("putIn", "", user: Users.Alice, address: "/docs/closed"));
    }

    [Fact]
    public async Task Pages_there_are_told_once_when_it_is_found()
    {
        await ZippedVaultAsync();
        LiveClient page = await LiveClient.ConnectAsync(App, Users.Alice, [ProblemNotifications.MessageName, ProblemLiveUpdates.MessageName],
            Cancellation, entryPath: "docs");
        _pages.Add(page);
        Tree.File("docs/vault/beside.md", "beside it");

        FolderProblemFinder.LookForProblemsEverywhere();
        FolderProblemFinder.LookForProblemsEverywhere();
        await WaitUntil(() => page.AllOf(ProblemNotifications.MessageName).Count > 0
                              && page.AllOf(ProblemLiveUpdates.MessageName).Any(list => list.GetArrayLength() == 1));
        await Task.Delay(200, Cancellation);

        Assert.Equal("/docs/vault needs attention: there are files next to its archive",
            page.AllOf(ProblemNotifications.MessageName).Single().GetProperty("text").GetString());
    }
}
