using System.Net;
using System.Net.Http.Json;
using LibGit2Sharp;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Configuration;
using Notes.Features.History;
using Notes.Features.ZippedFolders;

namespace Notes.Tests.Integration.ZippedFolders;

/// <summary>
/// Archived folders (<c>"archive": { "enabled": true }</c>): turning it on, using what is in them (unzipped on the way), zipping them again
/// once they aren't used, and their history. Each test has an app of its own, as which folders are unzipped is kept by the app.
/// </summary>
public sealed class ArchivedFolderTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    public async ValueTask DisposeAsync() => await App.DisposeAsync();

    private ArchivedFolders Archives => App.Services.GetRequiredService<ArchivedFolders>();
    private FolderUnzipper FolderUnzipper => App.Services.GetRequiredService<FolderUnzipper>();
    private FolderZipper FolderZipper => App.Services.GetRequiredService<FolderZipper>();

    private string Outer => Tree.Physical("docs/vault");

    /// <summary>docs/vault with two files, made an archived folder by an admin saving its configuration.</summary>
    private async Task ArchiveVaultAsync()
    {
        Tree.File("docs/vault/note.md", "inside");
        Tree.File("docs/vault/deeper/more.md", "more");
        string config = $$"""
                          {
                              "version": "{{Cfg.Version}}",
                              "gitignore": false,
                              "archive": { "enabled": true, "filetype": "7z", "compressionLevel": 1 },
                              "files": []
                          }
                          """;
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/vault?config", config));
    }

    private void AdvancePastIdle()
        => App.Time.Advance(TimeSpan.FromMinutes(App.Services.GetRequiredService<Config>().Archives.ZipAfterMinutes) + TimeSpan.FromSeconds(1));

    private async Task RunZipJobAsync()
    {
        using IServiceScope scope = App.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ZipIdleArchivesJob>().RunAsync();
    }

    /// <summary>What the file holds, as a download reads it.</summary>
    private async Task<string> ContentsOf(TestUser user, string address)
    {
        HttpResponseMessage response = await Client.GetAsync(user, address + "?download");
        await AssertStatus(HttpStatusCode.OK, response);
        return await BodyOf(response);
    }

    /// <summary>The configuration of an archived folder with the permissions.</summary>
    private static string ArchivedWith(System.Text.Json.Nodes.JsonObject? perms = null)
    {
        System.Text.Json.Nodes.JsonObject config = System.Text.Json.Nodes.JsonNode.Parse(perms is null ? Cfg.Folder() : Cfg.Folder(perms))!.AsObject();
        config["archive"] = new System.Text.Json.Nodes.JsonObject { ["enabled"] = true };
        return config.ToJsonString();
    }

    private string[] OnDiskInOuter() => [.. Directory.EnumerateFileSystemEntries(Outer).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];

    [Fact]
    public async Task Turning_it_on_keeps_everything_where_it_was_for_the_users()
    {
        await ArchiveVaultAsync();

        // On disk the folder only has its configuration now (what was in it is its unzipped copy, mounted in its place)
        Assert.Equal([".config.json"], OnDiskInOuter());
        Assert.NotNull(Archives.MountedAt(Outer));
        Assert.Equal("inside", await ContentsOf(Users.Alice, "/docs/vault/note.md"));
        Assert.Equal("more", await ContentsOf(Users.Alice, "/docs/vault/deeper/more.md"));
        string listing = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/vault"));
        Assert.Contains("note.md", listing);
    }

    [Fact]
    public async Task The_selection_says_whether_a_selected_archived_folder_is_zipped_or_unzipped_without_unzipping_it()
    {
        await ArchiveVaultAsync();
        HttpResponseMessage added = await Client.PostJsonAsync(Users.Alice, "/?selection=add", new { paths = new[] { "docs/vault", "docs/a.md" } });
        System.Text.Json.Nodes.JsonNode selection = System.Text.Json.Nodes.JsonNode.Parse(await BodyOf(added))!;
        Assert.Equal(["/docs/vault"], selection["status"]!["unzipped"]!.AsArray().Select(item => (string)item!));
        Assert.Empty(selection["status"]!["zipped"]!.AsArray());

        Assert.True(await FolderZipper.ZipAsync(Outer));
        selection = System.Text.Json.Nodes.JsonNode.Parse(await BodyOf(await Client.GetAsync(Users.Alice, "/?selection")))!;

        Assert.Equal(["/docs/vault"], selection["status"]!["zipped"]!.AsArray().Select(item => (string)item!));
        Assert.True(Archives.IsZipped(Outer));
    }

    [Fact]
    public async Task Zipped_it_holds_only_its_configuration_and_archive_and_is_unzipped_by_the_next_request()
    {
        await ArchiveVaultAsync();

        Assert.True(await FolderZipper.ZipAsync(Outer));

        Assert.Equal([".config.json", "_.7z"], OnDiskInOuter());
        Assert.True(Archives.IsZipped(Outer));
        Assert.Equal("more", await ContentsOf(Users.Alice, "/docs/vault/deeper/more.md"));
        Assert.NotNull(Archives.MountedAt(Outer));
    }

    [Fact]
    public async Task A_reference_into_a_zipped_one_is_a_link_which_unzips_nothing()
    {
        await ArchiveVaultAsync();
        _ = Tree.File("docs/references.md", "./vault/note.md ./vault/missing.md");
        string unzipped = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/references.md"));
        Assert.Contains("<a href=\"/docs/vault/note.md\" class=\"reference\">./vault/note.md</a>", unzipped);
        Assert.Contains("<span class=\"reference-not-found\">./vault/missing.md</span>", unzipped);

        Assert.True(await FolderZipper.ZipAsync(Outer));
        string zipped = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/references.md"));

        Assert.Contains("<a href=\"/docs/vault/note.md\">./vault/note.md</a> <a href=\"/docs/vault/missing.md\">./vault/missing.md</a>", zipped);
        Assert.True(Archives.IsZipped(Outer));
    }

    [Fact]
    public async Task Anonymous_users_see_it_but_get_nothing_unzipped_or_zipped_for_them()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Outer));

        // Listed, and its page tells them to log in, instead of unzipping it
        Assert.Contains("vault", await BodyOf(await Client.GetAsync(Users.Anonymous, "/docs")));
        HttpResponseMessage page = await Client.GetAsync(Users.Anonymous, "/docs/vault/note.md");
        await AssertStatus(HttpStatusCode.Unauthorized, page);
        Assert.Contains("zipped-needs-login", await BodyOf(page));
        await AssertStatus(HttpStatusCode.Unauthorized, await Client.GetAsync(Users.Anonymous, "/docs/vault/note.md?download"));
        await AssertStatus(HttpStatusCode.Unauthorized, await Client.GetAsync(Users.Anonymous, "/docs/vault?unzip"));
        Assert.True(Archives.IsZipped(Outer));

        // Unzipped by someone logged in, they may read it, but not zip it
        Assert.Equal("inside", await ContentsOf(Users.Alice, "/docs/vault/note.md"));
        Assert.Equal("inside", await ContentsOf(Users.Anonymous, "/docs/vault/note.md"));
        await AssertStatus(HttpStatusCode.Unauthorized, await Client.PostAsync(Users.Anonymous, "/docs/vault?zip=entry", ""));
        await AssertStatus(HttpStatusCode.Unauthorized, await Client.PostAsync(Users.Anonymous, "/docs?zip", ""));
        Assert.NotNull(Archives.MountedAt(Outer));
    }

    [Fact]
    public async Task What_was_saved_while_unzipped_is_in_the_archive_after_zipping()
    {
        await ArchiveVaultAsync();
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/vault/note.md", "changed"));

        Assert.True(await FolderZipper.ZipAsync(Outer));
        Assert.True(Archives.IsZipped(Outer));
        Assert.Equal("changed", await ContentsOf(Users.Alice, "/docs/vault/note.md"));
    }

    [Fact]
    public async Task It_is_zipped_again_once_it_was_not_used_for_a_while()
    {
        await ArchiveVaultAsync();

        await RunZipJobAsync();
        Assert.NotNull(Archives.MountedAt(Outer));

        AdvancePastIdle();
        await RunZipJobAsync();
        Assert.True(Archives.IsZipped(Outer));
    }

    [Fact]
    public async Task Using_it_keeps_it_unzipped()
    {
        await ArchiveVaultAsync();
        AdvancePastIdle();
        _ = await Client.GetAsync(Users.Alice, "/docs/vault/note.md");

        await RunZipJobAsync();

        Assert.NotNull(Archives.MountedAt(Outer));
    }

    [Fact]
    public async Task Who_may_not_open_it_does_not_get_it_unzipped()
    {
        await ArchiveVaultAsync();
        Tree.Config("docs/vault", ArchivedWith(Cfg.Perms(inherit: false, rwAllow: ["u:alice"])));
        Assert.True(await FolderZipper.ZipAsync(Outer));

        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Carol, "/docs/vault/note.md"));

        Assert.True(Archives.IsZipped(Outer));
    }

    [Fact]
    public async Task Asked_how_far_it_got_it_is_unzipped_and_says_so()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Outer));

        string answer = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/vault?unzip"));

        Assert.Contains("\"done\":true", answer);
        Assert.NotNull(Archives.MountedAt(Outer));
    }

    [Fact]
    public async Task Its_configuration_can_be_edited_while_it_is_zipped_without_unzipping_it()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Outer));

        string editor = await BodyOf(await Client.GetAsync(Users.Admin, "/docs/vault?config"));

        Assert.Contains("compressionLevel", editor);
        Assert.True(Archives.IsZipped(Outer));
    }

    [Fact]
    public async Task Turning_it_off_while_it_is_unzipped_puts_its_contents_back_and_sets_its_history_aside()
    {
        await ArchiveVaultAsync();
        App.Services.GetRequiredService<HistoryService>().CommitPending(CommitReason.Startup);

        HttpResponseMessage response = await Client.PostAsync(Users.Admin, "/docs/vault?config", Cfg.Folder());

        await AssertStatus(HttpStatusCode.OK, response);
        Assert.Null(Archives.MountedAt(Outer));
        Assert.Equal([".config.json", "deeper", "note.md"], OnDiskInOuter());
        Assert.Equal("inside", await ContentsOf(Users.Alice, "/docs/vault/note.md"));
        Assert.Equal("more", await ContentsOf(Users.Alice, "/docs/vault/deeper/more.md"));
        Assert.Null(Archives.ArchiveStateOf(Outer));
        // Its own history (a repository of its own) is kept apart, never deleted
        string aside = Tree.Physical("_/archived-history/docs/vault");
        Assert.Single(Directory.EnumerateDirectories(aside));
        Assert.True(File.Exists(Path.Combine(Directory.EnumerateDirectories(aside).Single(), "HEAD")));
    }

    [Fact]
    public async Task Turning_it_off_while_it_is_zipped_unzips_it_into_place()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Outer));

        HttpResponseMessage response = await Client.PostAsync(Users.Admin, "/docs/vault?config",
            ArchivedWith().Replace("\"enabled\":true", "\"enabled\":false"));

        await AssertStatus(HttpStatusCode.OK, response);
        Assert.Equal([".config.json", "deeper", "note.md"], OnDiskInOuter());
        Assert.Equal("more", await ContentsOf(Users.Alice, "/docs/vault/deeper/more.md"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task It_is_not_turned_off_over_files_next_to_its_archive(bool zipped)
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Outer));
        if (!zipped)
            Assert.Equal("inside", await ContentsOf(Users.Alice, "/docs/vault/note.md"));
        // (Put there on the server)
        await File.WriteAllTextAsync(Path.Combine(Outer, "Note.md"), "another", Cancellation);

        HttpResponseMessage response = await Client.PostAsync(Users.Admin, "/docs/vault?config", Cfg.Folder());

        await AssertStatus(HttpStatusCode.Conflict, response);
        Assert.Contains("/docs/vault needs attention", await BodyOf(response));
        Assert.Equal([".config.json", "Note.md", "_.7z"], OnDiskInOuter());
        Assert.Equal("another", await File.ReadAllTextAsync(Path.Combine(Outer, "Note.md"), Cancellation));
        // Still archived as before
        Assert.Equal(zipped ? ArchiveState.Zipped : ArchiveState.Unzipped, Archives.ArchiveStateOf(Outer));
        Assert.Equal("inside", await ContentsOf(Users.Alice, "/docs/vault/note.md"));
    }

    [Fact]
    public async Task A_new_filetype_is_written_at_the_next_zipping_in_place_of_the_old_archive()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Outer));
        Assert.Equal([".config.json", "_.7z"], OnDiskInOuter());

        string zip = ArchivedWith().Replace("\"enabled\":true", "\"enabled\":true,\"filetype\":\"zip\"");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/vault?config", zip));
        // Nothing happens until it is zipped again
        Assert.Equal([".config.json", "_.7z"], OnDiskInOuter());

        Assert.Equal("inside", await ContentsOf(Users.Alice, "/docs/vault/note.md"));
        Assert.True(await FolderZipper.ZipAsync(Outer));

        Assert.Equal([".config.json", "_.zip"], OnDiskInOuter());
        Assert.Equal("more", await ContentsOf(Users.Alice, "/docs/vault/deeper/more.md"));
    }

    [Fact]
    public async Task The_names_of_archives_are_reserved_everywhere()
    {
        Tree.File("docs/plain/a.md", "a");

        HttpResponseMessage response = await Client.PostAsync(Users.Alice, "/docs/plain/_.7z", "not an archive");

        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Forbidden,
            $"Got {response.StatusCode}");
        Assert.False(File.Exists(Tree.Physical("docs/plain/_.7z")));
    }

    [Fact]
    public async Task The_outer_history_keeps_its_configuration_but_not_its_archive_and_it_has_a_history_of_its_own()
    {
        await ArchiveVaultAsync();
        HistoryService history = App.Services.GetRequiredService<HistoryService>();
        history.CommitPending(CommitReason.Startup);
        Assert.True(await FolderZipper.ZipAsync(Outer));
        history.CommitPending(CommitReason.Startup);

        using (Repository outer = new(history.GitDirectory))
        {
            Commit latest = outer.Head.Tip;
            Assert.NotNull(latest["docs/vault/.config.json"]);
            Assert.Null(latest["docs/vault/_.7z"]);
            Assert.Null(latest["docs/vault/note.md"]);
        }

        // Its own history is in the archive: unzipped again, it has what was committed before it was zipped
        _ = await Client.GetAsync(Users.Alice, "/docs/vault/note.md");
        EntryLocationGitDirectory(out string gitDirectory);
        using Repository own = new(gitDirectory);
        Assert.NotNull(own.Head.Tip["note.md"]);
    }

    [Fact]
    public async Task Renaming_it_before_it_was_ever_zipped_it_stays_archived_and_unzipped()
    {
        await ArchiveVaultAsync();

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/vault?rename=renamed", ""));

        Assert.False(Directory.Exists(Outer));
        Assert.NotNull(Archives.MountedAt(Tree.Physical("docs/renamed")));
        Assert.Equal("inside", await ContentsOf(Users.Alice, "/docs/renamed/note.md"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Deleting_it_takes_its_folder_and_archive_away(bool zippedFirst)
    {
        await ArchiveVaultAsync();
        if (zippedFirst)
            Assert.True(await FolderZipper.ZipAsync(Outer));

        await AssertStatus(HttpStatusCode.OK, await Client.DeleteAsync(Users.Admin, "/docs/vault"));

        Assert.False(Directory.Exists(Outer));
        Assert.Null(Archives.MountedAt(Outer));
    }

    [Fact]
    public async Task Deleting_what_holds_it_takes_it_with_it()
    {
        await ArchiveVaultAsync();

        await AssertStatus(HttpStatusCode.OK, await Client.DeleteAsync(Users.Admin, "/docs"));

        Assert.False(Directory.Exists(Tree.Physical("docs")));
        Assert.Empty(Tree.Physical("_/temp/unzipped") is var copies && Directory.Exists(copies)
            ? Directory.EnumerateDirectories(copies, "*", SearchOption.AllDirectories).Where(path => path.EndsWith("vault", StringComparison.Ordinal))
            : []);
    }

    [Fact]
    public async Task What_is_in_it_that_the_user_may_not_read_keeps_them_from_deleting_it_also_while_it_is_zipped()
    {
        await ArchiveVaultAsync();
        // (In its unzipped copy, which is what the folder holds now)
        await File.WriteAllTextAsync(Path.Combine(Archives.MountedAt(Outer)!.PhysicalPath, "deeper", ".perms.json"),
            Cfg.PermsText(Cfg.Perms(inherit: false)), Cancellation);
        Assert.True(await FolderZipper.ZipAsync(Outer));

        HttpResponseMessage response = await Client.DeleteAsync(Users.Alice, "/docs/vault");

        Assert.False(response.IsSuccessStatusCode);
        Assert.Equal("inside", await ContentsOf(Users.Alice, "/docs/vault/note.md"));
    }

    [Fact]
    public async Task Moved_it_stays_archived_with_everything_in_it()
    {
        await ArchiveVaultAsync();

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Admin, "move", "team", "docs/vault"));

        Assert.False(Directory.Exists(Outer));
        Assert.Equal("more", await ContentsOf(Users.Admin, "/team/vault/deeper/more.md"));
        Assert.True(Archives.IsArchived(Tree.Physical("team/vault")));
    }

    [Fact]
    public async Task Moved_by_a_user_who_does_not_manage_configurations_it_still_goes_with_its_configuration_and_archive()
    {
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(rwAllow: ["u:alice"], cdAllow: ["u:alice"])));
        Tree.Config("team", Cfg.Folder(Cfg.Perms(rwAllow: ["u:alice"], cdAllow: ["u:alice"])));
        await ArchiveVaultAsync();

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Alice, "move", "team", "docs/vault"));

        Assert.True(Archives.IsArchived(Tree.Physical("team/vault")));
        Assert.Equal("inside", await ContentsOf(Users.Alice, "/team/vault/note.md"));
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/team/vault/_.7z?download"));
    }

    [Fact]
    public async Task A_copy_is_a_normal_folder_with_what_is_in_it_and_the_original_stays()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Outer));

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Admin, "copy", "team", "docs/vault"));

        Assert.Equal("more", Tree.Read("team/vault/deeper/more.md"));
        Assert.False(File.Exists(Tree.Physical("team/vault/_.7z")));
        Assert.Equal("inside", await ContentsOf(Users.Alice, "/docs/vault/note.md"));
    }

    [Fact]
    public async Task Renaming_what_holds_a_zipped_one_checks_what_is_in_it_and_it_moves_along()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Outer));

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs?rename=papers2", ""));

        Assert.True(File.Exists(Tree.Physical("papers2/vault/_.7z")));
        Assert.Equal("inside", await ContentsOf(Users.Admin, "/papers2/vault/note.md"));
    }

    [Fact]
    public async Task Its_archive_is_never_handed_out_as_a_file_also_not_to_admins_in_a_download_of_what_holds_it()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Outer));

        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Admin, "/docs/vault/_.7z?download"));
        foreach (TestUser user in new[] { Users.Admin, Users.Alice })
        {
            HttpResponseMessage response = await Client.GetAsync(user, "/docs?download");
            await AssertStatus(HttpStatusCode.OK, response);
            using System.IO.Compression.ZipArchive zip = new(await response.Content.ReadAsStreamAsync(Cancellation));
            Assert.DoesNotContain(zip.Entries, entry => entry.FullName.EndsWith("_.7z", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Downloading_it_unzips_it_and_gives_what_is_in_it()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Outer));

        HttpResponseMessage response = await Client.GetAsync(Users.Alice, "/docs/vault?download");

        await AssertStatus(HttpStatusCode.OK, response);
        using System.IO.Compression.ZipArchive zip = new(await response.Content.ReadAsStreamAsync(Cancellation));
        Assert.Contains(zip.Entries, entry => entry.FullName == "note.md");
    }

    private sealed record PreparedDto(Guid Id);

    private sealed record ZippedDto(string? Location);

    /// <summary>Waits for what runs apart from the request (the archive button zips in the background).</summary>
    private static async Task Eventually(Func<bool> condition, string what)
    {
        DateTime end = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (!condition())
        {
            if (DateTime.UtcNow > end)
                Assert.Fail("Timed out waiting until " + what);
            await Task.Delay(20, Cancellation);
        }
    }

    [Fact]
    public async Task An_admin_downloads_it_as_it_is_kept_zipped_first_and_named_after_it()
    {
        await ArchiveVaultAsync();
        Assert.NotNull(Archives.MountedAt(Outer));

        HttpResponseMessage prepared = await Client.PostJsonAsync(Users.Admin, "/docs/vault?archive=as-is", new { });
        await AssertStatus(HttpStatusCode.OK, prepared);
        Guid id = (await prepared.Content.ReadFromJsonAsync<PreparedDto>(Cancellation))!.Id;

        // Zipped for it: the download is the archive the folder is kept in now
        Assert.True(Archives.IsZipped(Outer));
        HttpResponseMessage download = await Client.GetAsync(Users.Admin, "/docs/vault?archive=" + id);
        await AssertStatus(HttpStatusCode.OK, download);
        Assert.Equal("vault.7z", download.Content.Headers.ContentDisposition?.FileNameStar ?? download.Content.Headers.ContentDisposition?.FileName);
        Assert.Equal(await File.ReadAllBytesAsync(Path.Combine(Outer, "_.7z"), Cancellation),
            await download.Content.ReadAsByteArrayAsync(Cancellation));
    }

    /// <summary>The names in a zip download of /docs, made with the dialog's options (and the folders kept as they are).</summary>
    private async Task<List<string>> NamesInDownloadOfDocsAsync(TestUser user, string[] asIs)
    {
        HttpResponseMessage prepared = await Client.PostJsonAsync(user, "/docs?archive=directory",
            new { format = "zip", compression = "store", password = "", asIs });
        await AssertStatus(HttpStatusCode.OK, prepared);
        Guid id = (await prepared.Content.ReadFromJsonAsync<PreparedDto>(Cancellation))!.Id;
        HttpResponseMessage download = await Client.GetAsync(user, "/docs?archive=" + id);
        await AssertStatus(HttpStatusCode.OK, download);
        using System.IO.Compression.ZipArchive zip = new(await download.Content.ReadAsStreamAsync(Cancellation));
        return [.. zip.Entries.Select(entry => entry.FullName)];
    }

    [Fact]
    public async Task In_a_download_of_what_holds_it_an_admin_gets_it_as_it_is_kept()
    {
        await ArchiveVaultAsync();
        Assert.NotNull(Archives.MountedAt(Outer));

        List<string> names = await NamesInDownloadOfDocsAsync(Users.Admin, ["docs/vault"]);

        // Zipped for it, and in it as its configuration and archive, as on disk
        Assert.True(Archives.IsZipped(Outer));
        Assert.Contains("vault/_.7z", names);
        Assert.Contains("vault/.config.json", names);
        Assert.DoesNotContain("vault/note.md", names);
    }

    [Fact]
    public async Task A_zipped_one_in_a_download_of_what_holds_it_is_unzipped_for_it()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Outer));

        List<string> names = await NamesInDownloadOfDocsAsync(Users.Alice, []);

        Assert.Contains("vault/note.md", names);
        Assert.Contains("vault/deeper/more.md", names);
        Assert.DoesNotContain(names, name => name.EndsWith("_.7z", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Only_admins_keep_folders_as_they_are_and_only_archived_ones_in_it()
    {
        await ArchiveVaultAsync();
        Tree.File("docs/plain/a.md", "a");

        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostJsonAsync(Users.Alice, "/docs?archive=directory",
            new { format = "zip", compression = "store", password = "", asIs = new[] { "docs/vault" } }));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.PostJsonAsync(Users.Admin, "/docs?archive=directory",
            new { format = "zip", compression = "store", password = "", asIs = new[] { "docs/plain" } }));
    }

    [Fact]
    public async Task Many_folders_can_be_kept_as_they_are()
    {
        await ArchiveVaultAsync();

        // (As long as the paths of many folders: the same one again and again counts once)
        List<string> names = await NamesInDownloadOfDocsAsync(Users.Admin, [.. Enumerable.Repeat("docs/vault", 1000)]);

        Assert.Contains("vault/_.7z", names);
    }

    [Fact]
    public async Task The_dialog_shows_which_archived_folders_are_in_the_download()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Outer));

        string admin = await BodyOf(await Client.GetAsync(Users.Admin, "/docs?fragment=archive"));
        string alice = await BodyOf(await Client.GetAsync(Users.Alice, "/docs?fragment=archive"));

        // An admin chooses for each, anyone else is only told that they are unzipped for it
        Assert.Matches("data-path=\"docs/vault\"\\s+data-label=\"vault\" data-inside=\"\" data-zipped=\"true\"", admin);
        Assert.DoesNotContain("archive-folders-user", admin);
        Assert.Contains("archive-folders-user", alice);
        Assert.DoesNotContain("docs/vault", alice);
    }

    [Fact]
    public async Task The_toolbar_zips_only_the_folder_it_is_in_and_sends_the_page_out_of_it()
    {
        await ArchiveVaultAsync();
        Tree.File("docs/other/x.md", "x");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/other?config",
            ArchivedWith()));
        string other = Tree.Physical("docs/other");
        Assert.NotNull(Archives.MountedAt(other));

        string page = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/vault"));
        Assert.Contains("id=\"zip-entry-button\"", page);
        HttpResponseMessage zipped = await Client.PostAsync(Users.Alice, "/docs/vault?zip=entry", "");

        await AssertStatus(HttpStatusCode.OK, zipped);
        Assert.Contains("\"/docs\"", await BodyOf(zipped));
        await Eventually(() => Archives.IsZipped(Outer) && Archives.ZipStatusOf(Outer) is null, "it is zipped");
        Assert.NotNull(Archives.MountedAt(other));
        Assert.DoesNotContain("id=\"zip-entry-button\"", await BodyOf(await Client.GetAsync(Users.Alice, "/docs")));
    }

    [Fact]
    public async Task Zipping_one_that_is_zipped_already_is_done_at_once_and_one_that_isnt_archived_is_refused()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Outer));
        Tree.File("docs/plain/a.md", "a");

        // (A page that still showed it unzipped)
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/docs/vault?zip=entry", ""));
        Assert.True(Archives.IsZipped(Outer));

        HttpResponseMessage refused = await Client.PostAsync(Users.Alice, "/docs/plain?zip=entry", "");
        await AssertStatus(HttpStatusCode.BadRequest, refused);
        Assert.Contains("not an archived directory", await BodyOf(refused));
    }

    [Fact]
    public async Task Only_admins_download_it_as_it_is_kept_and_only_an_archived_one()
    {
        await ArchiveVaultAsync();
        Tree.File("docs/plain/a.md", "a");

        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostJsonAsync(Users.Alice, "/docs/vault?archive=as-is", new { }));
        await AssertStatus(HttpStatusCode.BadRequest, await Client.PostJsonAsync(Users.Admin, "/docs/plain?archive=as-is", new { }));
    }

    [Fact]
    public async Task The_archive_button_zips_what_is_unzipped_and_sends_the_page_out_of_it()
    {
        await ArchiveVaultAsync();
        Assert.NotNull(Archives.MountedAt(Outer));

        HttpResponseMessage response = await Client.PostAsync(Users.Alice, "/docs/vault/deeper?zip");

        await AssertStatus(HttpStatusCode.OK, response);
        Assert.Equal("/docs", (await response.Content.ReadFromJsonAsync<ZippedDto>(Cancellation))!.Location);
        await Eventually(() => Archives.IsZipped(Outer) && Archives.ZipStatusOf(Outer) is null, "it is zipped");
    }

    [Fact]
    public async Task The_archive_button_is_shown_while_something_is_unzipped_and_the_listing_marks_how_it_is_kept()
    {
        await ArchiveVaultAsync();

        string unzipped = await BodyOf(await Client.GetAsync(Users.Alice, "/docs"));
        Assert.Contains("data-archived-mark=\"unzipped\"", unzipped);
        Assert.Contains("<li class=\"nav-item\" data-zip-item>", unzipped);

        Assert.True(await FolderZipper.ZipAsync(Outer));
        string zipped = await BodyOf(await Client.GetAsync(Users.Alice, "/docs"));
        Assert.Contains("data-archived-mark=\"zipped\"", zipped);
        Assert.Contains("data-zip-item hidden", zipped);
    }

    // ---- While it is being zipped

    private sealed record ZippingDto(string? State, Notes.Features.Helpers.WorkStatus? Status = null);

    /// <summary>
    /// Holds every zipping once its new archive is written (before it is checked), until <c>release</c> is set; <c>reached</c> is set when one
    /// gets there.
    /// </summary>
    private (ManualResetEventSlim Reached, ManualResetEventSlim Release) HoldZippingOnceWritten()
    {
        ManualResetEventSlim reached = new();
        ManualResetEventSlim release = new();
        App.Services.GetRequiredService<FolderArchiver>().StepReached = step =>
        {
            if (step != ArchiveStep.ArchiveWritten)
                return;
            reached.Set();
            _ = release.Wait(TimeSpan.FromSeconds(30));
        };
        return (reached, release);
    }

    private async Task<ZippingDto> ZippingOf(string address)
    {
        HttpResponseMessage response = await Client.GetAsync(Users.Alice, address + "?zipping");
        await AssertStatus(HttpStatusCode.OK, response);
        return (await response.Content.ReadFromJsonAsync<ZippingDto>(Cancellation))!;
    }

    [Fact]
    public async Task While_it_is_zipped_the_listing_shows_how_far_and_asking_does_not_stop_it()
    {
        await ArchiveVaultAsync();
        AdvancePastIdle();
        (ManualResetEventSlim reached, ManualResetEventSlim release) = HoldZippingOnceWritten();

        Task zipping = Task.Run(RunZipJobAsync, Cancellation);
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30), Cancellation));

        ZippingDto state = await ZippingOf("/docs/vault");
        Assert.Equal("zipping", state.State);
        // All of it is written, which is the second of its five steps
        Assert.Equal(Notes.Features.Helpers.WorkPhases.Writing, state.Status?.Phase);
        Assert.Equal((2, 5, 1d), (state.Status!.Step, state.Status.Steps, state.Status.Fraction));
        // (Its own history goes into its archive too, so there are more files than the two the user made)
        Assert.True(state.Status!.TotalFiles >= 2);
        Assert.Equal(state.Status.TotalFiles, state.Status.Files);
        string listing = await BodyOf(await Client.GetAsync(Users.Alice, "/docs"));
        Assert.Contains("data-archived-mark=\"zipping\"", listing);
        Assert.Contains("data-zipping-address=\"/docs/vault\"", listing);

        release.Set();
        await zipping;

        Assert.True(Archives.IsZipped(Outer));
        Assert.Equal("zipped", (await ZippingOf("/docs/vault")).State);
    }

    [Fact]
    public async Task Opening_it_while_it_is_zipped_stops_that_and_its_copy_is_used_as_before()
    {
        await ArchiveVaultAsync();
        AdvancePastIdle();
        (ManualResetEventSlim reached, ManualResetEventSlim release) = HoldZippingOnceWritten();
        Task zipping = Task.Run(RunZipJobAsync, Cancellation);
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30), Cancellation));

        // What a request into it does (ArchiveGate): it looks zipped, so it is unzipped, which stops the zipping first
        UnzipJob opening = FolderUnzipper.Unzip(Outer);
        release.Set();
        await zipping;

        Assert.Null(await opening.Finished);
        Assert.NotNull(Archives.MountedAt(Outer));
        // Never zipped: no archive, nor the new one that was being written
        Assert.Equal([".config.json"], OnDiskInOuter());
        Assert.Equal("inside", await ContentsOf(Users.Alice, "/docs/vault/note.md"));
        Assert.Equal("unzipped", (await ZippingOf("/docs/vault")).State);
    }

    [Fact]
    public async Task Zipping_that_a_move_waits_for_is_not_stopped_by_opening()
    {
        await ArchiveVaultAsync();
        (ManualResetEventSlim reached, ManualResetEventSlim release) = HoldZippingOnceWritten();
        // (As WhileZippedAsync zips: it may not be stopped)
        Task<bool> zipping = Task.Run(() => FolderZipper.ZipAsync(Outer), Cancellation);
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30), Cancellation));

        UnzipJob opening = FolderUnzipper.Unzip(Outer);
        release.Set();

        Assert.True(await zipping);
        // Zipped, then unzipped again for who opened it
        Assert.Null(await opening.Finished);
        Assert.Equal([".config.json", "_.7z"], OnDiskInOuter());
        Assert.NotNull(Archives.MountedAt(Outer));
    }

    [Fact]
    public async Task Its_history_button_says_it_is_an_archived_folder_not_a_bridge()
    {
        await ArchiveVaultAsync();

        string admin = await BodyOf(await Client.GetAsync(Users.Admin, "/docs/vault/note.md"));

        Assert.Matches(@"id=""history-button""[^>]* data-disabled-reason=""[^""]*archived folder[^""]*""", admin);
        Assert.DoesNotContain("bridge (Config:Bridges)", admin);
    }

    [Fact]
    public async Task Only_who_may_read_it_is_told_how_it_is_kept()
    {
        await ArchiveVaultAsync();
        Tree.Config("docs/vault", ArchivedWith(Cfg.Perms(inherit: false, rwAllow: ["u:alice"])));

        Assert.Equal("unzipped", (await ZippingOf("/docs/vault")).State);
        HttpResponseMessage carol = await Client.GetAsync(Users.Carol, "/docs/vault?zipping");
        Assert.True(carol.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"Carol got {carol.StatusCode}");
    }

    [Fact]
    public async Task A_request_while_it_is_zipped_for_the_first_time_finds_what_is_in_it()
    {
        await ArchiveVaultAsync();
        (ManualResetEventSlim reached, ManualResetEventSlim release) = HoldZippingOnceWritten();
        // Not mounted while it is written, and no archive yet: the request must not find the folder empty
        Task<bool> zipping = Task.Run(() => FolderZipper.ZipAsync(Outer), Cancellation);
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30), Cancellation));

        Task<string> reading = ContentsOf(Users.Alice, "/docs/vault/note.md");
        await Task.Delay(300, Cancellation);
        release.Set();

        Assert.Equal("inside", await reading);
        Assert.True(await zipping);
    }

    private void EntryLocationGitDirectory(out string gitDirectory)
        => gitDirectory = Path.Combine(Archives.MountedAt(Outer)!.DataDirectory, "history");

    [Fact]
    public async Task The_card_of_a_reference_does_not_unzip_it()
    {
        await ArchiveVaultAsync();
        Assert.True(await FolderZipper.ZipAsync(Outer));

        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/docs/vault/note.md?card"));

        Assert.False(File.Exists(Tree.Physical("docs/vault/note.md")));
    }

    [Fact]
    public async Task Keywords_of_what_is_directly_in_it_count_while_it_is_zipped_and_those_further_inside_do_not()
    {
        await ArchiveVaultAsync();
        FolderConfigStore configs = App.Services.GetRequiredService<FolderConfigStore>();
        configs.WriteKeywordsText(Outer, Cfg.Keywords("\"keywords\": [{ \"name\": \"thevault\" }]", ("note.md", """{ "name": "thenote", "title": "The note" }""")));
        configs.WriteKeywordsText(Path.Combine(Archives.MountedAt(Outer)!.PhysicalPath, "deeper"), Cfg.Keywords("", ("more.md", """{ "name": "themore" }""")));
        // (Next to the archive, not in it, so that they count while it is zipped)
        Assert.True(Tree.IsFile("docs/vault/.keywords.json"));
        Tree.Keywords("docs", Cfg.Keywords("\"includeFrom\": [{ \"path\": \"vault\", \"recursive\": true }]"));
        _ = Tree.File("docs/keywords.md", "thevault, thenote, <thenote:inplace> and themore.");

        string unzipped = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/keywords.md"));
        Assert.Contains("<a href=\"/docs/vault\" class=\"reference\">thevault</a>, <a href=\"/docs/vault/note.md\" class=\"reference\">The note</a>, inside and "
            + "<a href=\"/docs/vault/deeper/more.md\" class=\"reference\">themore</a>.", unzipped);

        Assert.True(await FolderZipper.ZipAsync(Outer));
        string zipped = await BodyOf(await Client.GetAsync(Users.Alice, "/docs/keywords.md"));
        // (Its title isn't told, as with a password: nothing but the way there is known)
        Assert.Contains("<a href=\"/docs/vault\">thevault</a>, <a href=\"/docs/vault/note.md\">thenote</a>, <a href=\"/docs/vault/note.md\">thenote</a> "
            + "and themore.", zipped);
        Assert.True(Archives.IsZipped(Outer));

        // Following the link unzips it, and all of them count again
        Assert.Equal("inside", await ContentsOf(Users.Alice, "/docs/vault/note.md"));
        Assert.Contains("class=\"reference\">themore</a>", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/keywords.md")));
    }

    [Fact]
    public async Task It_is_pinned_for_everyone_beside_its_archive_whether_it_is_zipped_or_not()
    {
        await ArchiveVaultAsync();
        foreach (bool isZipped in new[] { false, true })
        {
            if (isZipped)
            {
                AdvancePastIdle();
                await RunZipJobAsync();
            }
            Assert.Equal(isZipped, Archives.IsZipped(Outer));
            // (Not kept as long as that takes)
            SelectionSnapshotDto selection = await SelectAsync(Users.Admin, "docs/vault");

            await AssertStatus(HttpStatusCode.NoContent, await Client.PostJsonAsync(Users.Admin, "/docs?pin=everyone", new { version = selection.Version }));
            Assert.Contains("\"pinned\": true", Tree.ReadConfig("docs/vault"));
            Assert.Contains("id=\"pinned-group\"", await BodyOf(await Client.GetAsync(Users.Alice, "/docs")));
            Assert.Equal(isZipped, Archives.IsZipped(Outer));

            await AssertStatus(HttpStatusCode.NoContent, await Client.PostJsonAsync(Users.Admin, "/docs?unpin=everyone", new { version = selection.Version }));
            Assert.DoesNotContain("\"pinned\"", Tree.ReadConfig("docs/vault"));
        }
        Assert.Equal("inside", await ContentsOf(Users.Alice, "/docs/vault/note.md"));
    }
}
