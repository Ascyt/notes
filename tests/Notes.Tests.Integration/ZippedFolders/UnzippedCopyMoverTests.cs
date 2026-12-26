using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.ZippedFolders;

namespace Notes.Tests.Integration.ZippedFolders;

/// <summary>
/// Renaming, moving and deleting what holds unzipped archived folders takes their copies along, without zipping them (<see cref="UnzippedCopyMover"/>),
/// also when it fails or the app stops in the middle. Each test has an app of its own, as which folders are unzipped is kept by the app.
/// </summary>
public sealed class UnzippedCopyMoverTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    public async ValueTask DisposeAsync() => await App.DisposeAsync();

    private ArchivedFolders Archives => App.Services.GetRequiredService<ArchivedFolders>();
    private FolderZipper FolderZipper => App.Services.GetRequiredService<FolderZipper>();
    private UnzippedCopyMover Mover => App.Services.GetRequiredService<UnzippedCopyMover>();

    private static string ArchivedConfig()
    {
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = new JsonObject { ["enabled"] = true };
        return config.ToJsonString();
    }

    /// <summary>The folder archived with an old state of its note, and unzipped with a new one, which is nowhere else.</summary>
    private async Task UnzippedAsync(string folder)
    {
        Tree.File(folder + "/note.md", "old");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, $"/{folder}?config", ArchivedConfig()));
        Assert.True(await FolderZipper.ZipAsync(Tree.Physical(folder)));
        Assert.Equal("old", await ContentsOf($"/{folder}/note.md"));
        await File.WriteAllTextAsync(Path.Combine(CopyOf(folder), "note.md"), "new", Cancellation);
    }

    private string CopyOf(string folder) => Archives.MountedAt(Tree.Physical(folder))!.PhysicalPath;

    private byte[] ArchiveOf(string folder) => File.ReadAllBytes(Tree.Physical(folder + "/_.7z"));

    private async Task<string> ContentsOf(string address)
    {
        HttpResponseMessage response = await Client.GetAsync(Users.Admin, address + "?download");
        await AssertStatus(HttpStatusCode.OK, response);
        return await BodyOf(response);
    }

    /// <summary>Nothing is left of taking the copies along: no marker, and nothing next to one.</summary>
    private void AssertNoMarkers(string location = "")
        => Assert.True(Tree.Physical(Path.Combine(location, "_/temp/zipping/moving")) is var moving
            && (!Directory.Exists(moving) || !Directory.EnumerateFileSystemEntries(moving).Any()));

    private async Task AssertStillUnzippedAsync(string folder, byte[] archive)
    {
        Assert.NotNull(Archives.MountedAt(Tree.Physical(folder)));
        Assert.Equal(archive, ArchiveOf(folder));
        Assert.Equal("new", await ContentsOf($"/{folder}/note.md"));
        AssertNoMarkers();
    }

    [Theory]
    [InlineData("renamed")]
    [InlineData("VAULT")]
    public async Task Renamed_it_stays_unzipped_and_its_archive_is_not_written(string newName)
    {
        await UnzippedAsync("docs/vault");
        byte[] archive = ArchiveOf("docs/vault");

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/vault?rename=" + newName, ""));

        await AssertStillUnzippedAsync("docs/" + newName, archive);
        Assert.Contains(newName, Directory.EnumerateDirectories(Tree.Physical("_/temp/unzipped/docs")).Select(Path.GetFileName));
        // Zipped later, what was changed is in its archive
        Assert.True(await FolderZipper.ZipAsync(Tree.Physical("docs/" + newName)));
        Assert.Equal("new", await ContentsOf($"/docs/{newName}/note.md"));
    }

    [Fact]
    public async Task What_holds_several_takes_them_all_along_also_one_in_another()
    {
        await UnzippedAsync("docs/box/one");
        await UnzippedAsync("docs/box/deeper/two");
        // (Made while the outer one is unzipped, so that it is in its copy)
        await File.WriteAllTextAsync(Path.Combine(Directory.CreateDirectory(Path.Combine(CopyOf("docs/box/one"), "inner")).FullName, "note.md"), "innermost",
            Cancellation);
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/box/one/inner?config", ArchivedConfig()));

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/box?rename=chest", ""));

        Assert.False(Directory.Exists(Tree.Physical("docs/box")));
        Assert.False(Directory.Exists(Tree.Physical("_/temp/unzipped/docs/box")));
        Assert.Equal("new", await ContentsOf("/docs/chest/one/note.md"));
        Assert.Equal("new", await ContentsOf("/docs/chest/deeper/two/note.md"));
        Assert.Equal("innermost", await ContentsOf("/docs/chest/one/inner/note.md"));
        Assert.Equal(3, App.Services.GetRequiredService<Notes.Features.Bridges.EntryLocations>().UnzippedArchives.Count());
        AssertNoMarkers();
    }

    [Fact]
    public async Task Moved_within_its_location_it_stays_unzipped()
    {
        await UnzippedAsync("docs/vault");
        byte[] archive = ArchiveOf("docs/vault");

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Admin, "move", "team", "docs/vault"));

        await AssertStillUnzippedAsync("team/vault", archive);
        Assert.Null(Archives.MountedAt(Tree.Physical("docs/vault")));
    }

    [Fact]
    public async Task Moved_into_another_archived_one_it_is_zipped_first()
    {
        await UnzippedAsync("docs/vault");
        await UnzippedAsync("team/outer");

        await AssertStatus(HttpStatusCode.OK, await TransferAsync(Users.Admin, "move", "team/outer", "docs/vault"));

        Assert.True(File.Exists(Path.Combine(CopyOf("team/outer"), "vault", "_.7z")));
        Assert.False(Directory.Exists(Tree.Physical("_/temp/unzipped/docs/vault")));
        Assert.Equal("new", await ContentsOf("/team/outer/vault/note.md"));
    }

    [Theory]
    [InlineData("docs/vault")]
    [InlineData("docs")]
    public async Task Deleted_its_copy_is_gone_too(string deleted)
    {
        await UnzippedAsync("docs/vault");
        string copy = CopyOf("docs/vault");

        await AssertStatus(HttpStatusCode.OK, await Client.DeleteAsync(Users.Admin, "/" + deleted));

        Assert.False(Directory.Exists(Tree.Physical(deleted)));
        Assert.False(Directory.Exists(copy));
        Assert.Null(Archives.MountedAt(Tree.Physical("docs/vault")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Tree.Physical("_/temp/zipping/deleting")));
        AssertNoMarkers();
    }

    [Theory]
    [InlineData("rename")]
    [InlineData("move")]
    [InlineData("delete")]
    public async Task What_fails_after_the_copies_were_taken_puts_them_back(string kind)
    {
        await UnzippedAsync("docs/vault");
        byte[] archive = ArchiveOf("docs/vault");
        Mover.StepReached = step =>
        {
            if (step != "copies")
                return;
            Assert.False(Directory.Exists(Tree.Physical("_/temp/unzipped/docs/vault")));
            throw new IOException("The test lets it fail.");
        };

        HttpResponseMessage response = kind switch
        {
            "rename" => await Client.PostAsync(Users.Admin, "/docs/vault?rename=renamed", ""),
            "move" => await TransferAsync(Users.Admin, "move", "team", "docs/vault"),
            _ => await Client.DeleteAsync(Users.Admin, "/docs/vault")
        };

        await AssertStatus(HttpStatusCode.Conflict, response);
        await AssertStillUnzippedAsync("docs/vault", archive);
        Assert.False(Directory.Exists(Tree.Physical("_/temp/unzipped/docs/renamed")));
    }

    [Fact]
    public async Task While_it_is_taken_along_nobody_finds_it_empty()
    {
        await UnzippedAsync("docs/vault");
        bool? wasZippedThen = null, newPlaceToo = null;
        Mover.StepReached = _ =>
        {
            wasZippedThen = Archives.IsZipped(Tree.Physical("docs/vault"));
            newPlaceToo = Archives.IsZipped(Tree.Physical("docs/renamed"));
        };

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/vault?rename=renamed", ""));

        // (What asks for it waits for its gate then, which is held)
        Assert.True(wasZippedThen);
        Assert.True(newPlaceToo);
        Assert.False(Archives.IsZipped(Tree.Physical("docs/renamed")));
    }

    // ---- The app stops in the middle: laid out on the disk as it is then, before the start

    private Task StartAsync() => App.Services.GetRequiredService<ArchivedFolderRecovery>().RecoverAsync();

    private void Marker(string from, string? to)
        => Tree.File("_/temp/zipping/moving/abc.json", JsonSerializer.Serialize(new { From = from, To = to }));

    [Theory]
    // Whether the entry, and its copies, had been moved
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task Stopped_while_it_was_renamed_the_copy_is_where_the_folder_is(bool entryWasMoved, bool copyWasMoved)
    {
        Tree.Config(entryWasMoved ? "docs/renamed" : "docs/vault", ArchivedConfig());
        Tree.File($"_/temp/unzipped/docs/{(copyWasMoved ? "renamed" : "vault")}/note.md", "only in the copy");
        Marker("docs/vault", "docs/renamed");

        await StartAsync();

        Assert.Equal("only in the copy", await ContentsOf($"/docs/{(entryWasMoved ? "renamed" : "vault")}/note.md"));
        Assert.False(Directory.Exists(Tree.Physical($"docs/{(entryWasMoved ? "vault" : "renamed")}")));
        Assert.Single(Directory.EnumerateDirectories(Tree.Physical("_/temp/unzipped/docs")));
        AssertNoMarkers();
    }

    [Fact]
    public async Task Stopped_before_it_was_deleted_the_copy_goes_back()
    {
        Tree.Config("docs/vault", ArchivedConfig());
        Tree.File("_/temp/zipping/moving/abc/note.md", "only in the copy");
        Marker("docs/vault", null);

        await StartAsync();

        Assert.Equal("only in the copy", await ContentsOf("/docs/vault/note.md"));
        AssertNoMarkers();
    }

    [Fact]
    public async Task Stopped_after_it_was_deleted_the_copy_is_deleted()
    {
        Tree.File("_/temp/zipping/moving/abc/note.md", "of a deleted one");
        Marker("docs/vault", null);

        await StartAsync();

        AssertNoMarkers();
        Assert.False(Directory.Exists(Tree.Physical("docs/vault")));
        DateTime end = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (Directory.EnumerateFileSystemEntries(Tree.Physical("_/temp/zipping/deleting")).Any())
        {
            Assert.True(DateTime.UtcNow < end, "What was left is deleted behind the start");
            await Task.Delay(20, Cancellation);
        }
    }

    [Fact]
    public async Task A_marker_that_was_only_half_written_changes_nothing()
    {
        Tree.Config("docs/vault", ArchivedConfig());
        Tree.File("_/temp/unzipped/docs/vault/note.md", "in the copy");
        Tree.File("_/temp/zipping/moving/abc.json", "{\"From\":\"do");

        await StartAsync();

        Assert.Equal("in the copy", await ContentsOf("/docs/vault/note.md"));
        AssertNoMarkers();
    }
}
