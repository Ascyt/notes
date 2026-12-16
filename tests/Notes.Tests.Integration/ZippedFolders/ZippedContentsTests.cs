using System.Net;
using System.Security.Claims;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Helpers;
using Notes.Features.ZippedFolders;
using Notes.Features.ZippedFolders.Problems;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.ZippedFolders;

/// <summary>
/// Moving, renaming and deleting zipped folders without unzipping them (docs/development/storage-operations.md): what is in them is checked all the
/// same, from their archives. Each test has an app of its own, as which folders are unzipped is kept by the app.
/// </summary>
public sealed class ZippedContentsTests : PasswordTest, IAsyncDisposable
{
    private const string Secret = "geheim 🔑";

    private int _unzipped;

    public ZippedContentsTests() : base(new NotesAppFactory())
        => App.Services.GetRequiredService<FolderArchiver>().StepReached = step =>
        {
            if (step == ArchiveStep.Unzipping)
                _ = Interlocked.Increment(ref _unzipped);
        };

    public async ValueTask DisposeAsync() => await App.DisposeAsync();

    private ArchivedFolders Archives => App.Services.GetRequiredService<ArchivedFolders>();
    private FolderZipper FolderZipper => App.Services.GetRequiredService<FolderZipper>();
    private FolderUnzipper FolderUnzipper => App.Services.GetRequiredService<FolderUnzipper>();
    private ArchivePasswords Passwords => App.Services.GetRequiredService<ArchivePasswords>();

    private string Vault => Tree.Physical("docs/vault");
    private string Checking => Tree.Physical("_/temp/zipping/checking");

    private static string ArchivedConfig(string filetype = "7z", string? password = null, string? passwordHash = null)
    {
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        if (password is not null)
            config["password"] = password;
        if (passwordHash is not null)
            config["passwordHash"] = passwordHash;
        config["archive"] = new JsonObject
            { ["enabled"] = true, ["filetype"] = filetype, ["encrypted"] = password is not null || passwordHash is not null };
        return config.ToJsonString();
    }

    /// <summary>
    /// docs/vault with two files, archived and zipped, in a directory that Alice may change everything in. Then nothing counts as unzipped yet.
    /// </summary>
    /// <param name="change">What else is put into it (by its unzipped copy) before it is zipped.</param>
    private async Task<byte[]> ZippedVaultAsync(Action<string>? change = null, string filetype = "7z", string? password = null)
    {
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(rwAllow: ["u:alice"], cdAllow: ["u:alice"])));
        Tree.Config("team", Cfg.Folder(Cfg.Perms(rwAllow: ["u:alice"], cdAllow: ["u:alice"])));
        Tree.File("docs/vault/note.md", "inside");
        Tree.File("docs/vault/deeper/more.md", "more");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/vault?config", ArchivedConfig(filetype, password)));
        change?.Invoke(Archives.MountedAt(Vault)!.PhysicalPath);
        Assert.True(await FolderZipper.ZipAsync(Vault));
        Assert.Null(Archives.MountedAt(Vault));
        _unzipped = 0;
        return await File.ReadAllBytesAsync(ArchivedFolders.ArchiveFileOf(Vault)!, Cancellation);
    }

    /// <summary>docs/vault, zipped, with docs/vault/inner in it, which is archived itself.</summary>
    /// <param name="change">What is done in the unzipped copy of docs/vault, where inner has its archive already.</param>
    private async Task<byte[]> ZippedVaultWithInnerAsync(Action<string>? change = null, Action<string>? changeInner = null, string? innerPassword = null,
        string? password = null)
    {
        Tree.File("docs/vault/inner/deep.md", "deep inside");
        Tree.File("docs/vault/inner/below/deeper.md", "deeper");
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/vault/inner?config", ArchivedConfig(password: innerPassword)));
        changeInner?.Invoke(Archives.MountedAt(Tree.Physical("docs/vault/inner"))!.PhysicalPath);
        Assert.True(await FolderZipper.ZipAsync(Tree.Physical("docs/vault/inner")));
        return await ZippedVaultAsync(change, password: password);
    }

    private static void Write(string directory, string path, string text)
    {
        string file = Path.Combine(directory, path);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    private Task<HttpResponseMessage> TakeAsync(TestUser user, string how) => how switch
    {
        "move" => TransferAsync(user, "move", "team", "docs/vault"),
        "rename" => Client.PostAsync(user, "/docs/vault?rename=vault2", ""),
        _ => Client.DeleteAsync(user, "/docs/vault")
    };

    private void AssertNothingUnzipped()
    {
        Assert.Equal(0, _unzipped);
        Assert.False(Directory.Exists(Checking) && Directory.EnumerateFileSystemEntries(Checking).Any());
    }

    private async Task AssertRefusedAsync(HttpStatusCode status, HttpResponseMessage response, byte[] archive, params string[] says)
    {
        await AssertStatus(status, response);
        string body = await BodyOf(response);
        foreach (string text in says)
            Assert.Contains(text, body);
        AssertNothingUnzipped();
        Assert.Equal(archive, await File.ReadAllBytesAsync(ArchivedFolders.ArchiveFileOf(Vault)!, Cancellation));
    }

    private async Task<string> ContentsOf(TestUser user, string address)
    {
        HttpResponseMessage response = await Client.GetAsync(user, address + "?download");
        for (int tries = 0; response.StatusCode == HttpStatusCode.ServiceUnavailable && tries < 100; tries++)
        {
            await Task.Delay(100, Cancellation);
            response = await Client.GetAsync(user, address + "?download");
        }
        await AssertStatus(HttpStatusCode.OK, response);
        return await BodyOf(response);
    }

    [Theory]
    [InlineData("move", "7z")]
    [InlineData("move", "zip")]
    [InlineData("rename", "7z")]
    [InlineData("rename", "zip")]
    public async Task It_goes_as_the_archive_it_is_and_is_not_unzipped_for_it(string how, string filetype)
    {
        byte[] archive = await ZippedVaultAsync(filetype: filetype);

        await AssertStatus(HttpStatusCode.OK, await TakeAsync(Users.Alice, how));

        AssertNothingUnzipped();
        string now = how == "move" ? "team/vault" : "docs/vault2";
        Assert.False(Directory.Exists(Vault));
        Assert.Equal(archive, await File.ReadAllBytesAsync(Tree.Physical($"{now}/_.{filetype}"), Cancellation));
        Assert.Equal("more", await ContentsOf(Users.Alice, $"/{now}/deeper/more.md"));
    }

    [Fact]
    public async Task It_is_deleted_without_unzipping_it()
    {
        _ = await ZippedVaultAsync();

        await AssertStatus(HttpStatusCode.OK, await TakeAsync(Users.Alice, "delete"));

        AssertNothingUnzipped();
        Assert.False(Directory.Exists(Vault));
    }

    [Theory]
    [InlineData("move")]
    [InlineData("rename")]
    [InlineData("delete")]
    public async Task So_does_what_holds_it(string how)
    {
        byte[] archive = await ZippedVaultAsync();

        await AssertStatus(HttpStatusCode.OK, how switch
        {
            "move" => await TransferAsync(Users.Admin, "move", "team", "docs"),
            "rename" => await Client.PostAsync(Users.Admin, "/docs?rename=docs2", ""),
            _ => await Client.DeleteAsync(Users.Admin, "/docs")
        });

        AssertNothingUnzipped();
        Assert.False(Directory.Exists(Tree.Physical("docs")));
        if (how != "delete")
            Assert.Equal(archive, await File.ReadAllBytesAsync(Tree.Physical(how == "move" ? "team/docs/vault/_.7z" : "docs2/vault/_.7z"), Cancellation));
    }

    public static TheoryData<string, string> WhatForbids()
    {
        TheoryData<string, string> data = [];
        foreach (string how in new[] { "move", "rename", "delete" })
            foreach (string what in new[] { "unreadable directory", "unreadable file", "not to be deleted", "invalid configuration", "password" })
                data.Add(how, what);
        return data;
    }

    [Theory]
    [MemberData(nameof(WhatForbids))]
    public async Task What_is_in_it_that_the_user_may_not_take_is_found_in_its_archive(string how, string what)
    {
        string config = what switch
        {
            "unreadable directory" => Cfg.Folder(Cfg.Perms(inherit: false)),
            "unreadable file" => Cfg.Folder(Cfg.Perms(), ("more.md", Cfg.Perms(inherit: false))),
            "not to be deleted" => Cfg.Folder(Cfg.Perms(cdDeny: ["u:alice"])),
            "invalid configuration" => "{ this isn't one",
            _ => WithPassword(Cfg.Folder(), "another")
        };
        byte[] archive = await ZippedVaultAsync(copy => Write(copy, "deeper/.config.json", config));

        await AssertRefusedAsync(HttpStatusCode.Forbidden, await TakeAsync(Users.Alice, how), archive, "docs/vault/deeper");

        // An admin may, but for what a password locks
        HttpResponseMessage admin = await TakeAsync(Users.Admin, how);
        if (what == "password")
            await AssertRefusedAsync(HttpStatusCode.Forbidden, admin, archive);
        else
            await AssertStatus(HttpStatusCode.OK, admin);
        AssertNothingUnzipped();
    }

    [Fact]
    public async Task What_is_locked_in_it_goes_along_with_its_password()
    {
        _ = await ZippedVaultAsync(copy => Write(copy, "deeper/.config.json", WithPassword(Cfg.Folder(), "another")));

        await AssertStatus(HttpStatusCode.OK, await WithPasswordAsync(Users.Alice, HttpMethod.Post, "/docs/vault?rename=vault2", "another"));

        AssertNothingUnzipped();
        await AssertStatus(HttpStatusCode.OK, await GetWithPasswordAsync(Users.Alice, "/docs/vault2/deeper/more.md?download", "another"));
    }

    [Fact]
    public async Task What_the_user_does_not_know_of_in_it_goes_along_without_a_word()
    {
        byte[] archive = await ZippedVaultAsync(copy => Write(copy, "deeper/.perms.json", Cfg.PermsText(Cfg.Perms(listedDeny: ["u:alice"]))));

        HttpResponseMessage response = await TakeAsync(Users.Alice, "move");

        await AssertStatus(HttpStatusCode.OK, response);
        Assert.DoesNotContain("deeper", await BodyOf(response));
        AssertNothingUnzipped();
        Assert.Equal(archive, await File.ReadAllBytesAsync(Tree.Physical("team/vault/_.7z"), Cancellation));
    }

    [Fact]
    public async Task Selected_with_something_in_it_only_the_folder_is_moved()
    {
        _ = await ZippedVaultAsync();
        Assert.Null(await FolderUnzipper.Unzip(Vault).Finished);
        SelectionSnapshotDto selection = await SelectAsync(Users.Alice, "docs/vault", "docs/vault/deeper/more.md");
        Assert.True(await FolderZipper.ZipAsync(Vault));
        _unzipped = 0;

        await AssertStatus(HttpStatusCode.OK, await Client.PostJsonAsync(Users.Alice, "/team?transfer=move", new { version = selection.Version }));

        AssertNothingUnzipped();
        Assert.True(File.Exists(Tree.Physical("team/vault/_.7z")));
        Assert.False(File.Exists(Tree.Physical("team/more.md")));
    }

    // ---- An archive in an archive

    [Theory]
    [InlineData("move")]
    [InlineData("rename")]
    [InlineData("delete")]
    public async Task An_archived_folder_in_it_is_checked_too(string how)
    {
        byte[] archive = await ZippedVaultWithInnerAsync(
            changeInner: copy => Write(copy, "below/.perms.json", Cfg.PermsText(Cfg.Perms(inherit: false))));

        await AssertRefusedAsync(HttpStatusCode.Forbidden, await TakeAsync(Users.Alice, how), archive, "docs/vault/inner/below");
        await AssertStatus(HttpStatusCode.OK, await TakeAsync(Users.Admin, how));

        AssertNothingUnzipped();
        if (how == "delete")
            return;
        string now = how == "move" ? "team/vault" : "docs/vault2";
        Assert.Equal(archive, await File.ReadAllBytesAsync(Tree.Physical(now + "/_.7z"), Cancellation));
        Assert.Equal("deep inside", await ContentsOf(Users.Alice, $"/{now}/inner/deep.md"));
        Assert.Equal("deeper", await ContentsOf(Users.Admin, $"/{now}/inner/below/deeper.md"));
    }

    [Fact]
    public async Task Below_an_onLowestLevel_folder_they_are_checked_too()
    {
        JsonObject lowest = JsonNode.Parse(Cfg.Folder())!.AsObject();
        lowest["archive"] = new JsonObject { ["enabled"] = true, ["onLowestLevel"] = true };
        Tree.File("docs/vault/a/x.md", "x");
        Tree.File("docs/vault/a/sub/y.md", "y");
        Tree.Config("docs/vault/a", JsonWithoutArchive(Cfg.Folder()));
        Tree.Config("docs/vault/a/sub", JsonWithoutArchive(Cfg.Folder(Cfg.Perms(inherit: false))));
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/vault?config", lowest.ToJsonString()));
        Assert.True(await FolderZipper.ZipAsync(Tree.Physical("docs/vault/a")));
        Assert.True(File.Exists(Tree.Physical("docs/vault/a/_.7z")));
        _unzipped = 0;

        HttpResponseMessage refused = await Client.DeleteAsync(Users.Alice, "/docs/vault");
        await AssertStatus(HttpStatusCode.Forbidden, refused);
        await AssertStatus(HttpStatusCode.OK, await Client.DeleteAsync(Users.Admin, "/docs/vault"));

        AssertNothingUnzipped();
        Assert.False(Directory.Exists(Vault));
    }

    private static string JsonWithoutArchive(string config)
    {
        JsonObject json = JsonNode.Parse(config)!.AsObject();
        _ = json.Remove("archive");
        return json.ToJsonString();
    }

    [Fact]
    public async Task Zipped_in_one_that_is_unzipped_it_stays_zipped()
    {
        _ = await ZippedVaultWithInnerAsync();
        Assert.Null(await FolderUnzipper.Unzip(Vault).Finished);
        byte[] inner = await File.ReadAllBytesAsync(Path.Combine(Archives.MountedAt(Vault)!.PhysicalPath, "inner", "_.7z"), Cancellation);
        _unzipped = 0;

        await AssertStatus(HttpStatusCode.OK, await TakeAsync(Users.Alice, "move"));

        AssertNothingUnzipped();
        Assert.True(File.Exists(Tree.Physical("team/vault/_.7z")));
        Assert.Null(await FolderUnzipper.Unzip(Tree.Physical("team/vault")).Finished);
        Assert.Equal(inner, await File.ReadAllBytesAsync(Path.Combine(Archives.MountedAt(Tree.Physical("team/vault"))!.PhysicalPath, "inner", "_.7z"),
            Cancellation));
    }

    [Theory]
    [InlineData("move")]
    [InlineData("rename")]
    [InlineData("delete")]
    public async Task One_in_it_that_needs_attention_keeps_it_where_it_is(string how)
    {
        byte[] nextToIt = await ZippedVaultWithInnerAsync(change: copy => Write(copy, "inner/next to it.md", "x"));
        await AssertRefusedAsync(HttpStatusCode.Conflict, await TakeAsync(Users.Admin, how), nextToIt, "/docs/vault/inner needs attention",
            "files next to its archive");
    }

    [Fact]
    public async Task So_does_one_in_it_that_is_not_set_to_be_archived_or_whose_archive_is_damaged()
    {
        byte[] archive = await ZippedVaultWithInnerAsync(change: copy => Write(copy, "inner/.config.json", Cfg.Folder()));
        await AssertRefusedAsync(HttpStatusCode.Conflict, await TakeAsync(Users.Admin, "move"), archive, "/docs/vault/inner needs attention",
            "isn't set to be archived");

        Assert.Null(await FolderUnzipper.Unzip(Vault).Finished);
        string inner = Path.Combine(Archives.MountedAt(Vault)!.PhysicalPath, "inner");
        Write(inner, ".config.json", ArchivedConfig());
        await File.WriteAllBytesAsync(Path.Combine(inner, "_.7z"), [1, 2, 3], Cancellation);
        Assert.True(await FolderZipper.ZipAsync(Vault));
        _unzipped = 0;
        archive = await File.ReadAllBytesAsync(ArchivedFolders.ArchiveFileOf(Vault)!, Cancellation);
        await AssertRefusedAsync(HttpStatusCode.Conflict, await TakeAsync(Users.Admin, "move"), archive, "/docs/vault/inner needs attention",
            "can't be read");
        // (It is told there, not remembered of a path that isn't on the disk)
        Assert.Empty(App.Services.GetRequiredService<FolderProblems>().All);
    }

    // ---- Encrypted

    [Fact]
    public async Task Encrypted_it_is_read_with_its_password_which_is_forgotten_then()
    {
        byte[] archive = await ZippedVaultAsync(password: Secret);
        Assert.False(Passwords.Knows(Vault));

        // Locked: refused like anything that is
        await AssertRefusedAsync(HttpStatusCode.Forbidden, await TakeAsync(Users.Alice, "rename"), archive);
        await AssertStatus(HttpStatusCode.OK, await WithPasswordAsync(Users.Alice, HttpMethod.Post, "/docs/vault?rename=vault2", Secret));

        AssertNothingUnzipped();
        Assert.Equal(archive, await File.ReadAllBytesAsync(Tree.Physical("docs/vault2/_.7z"), Cancellation));
        Assert.False(Passwords.Knows(Vault));
        Assert.False(Passwords.Knows(Tree.Physical("docs/vault2")));
    }

    [Fact]
    public async Task Unlocked_but_its_password_forgotten_it_is_asked_for_before_anything_begins()
    {
        byte[] archive = await ZippedVaultAsync(password: Secret);
        (_, string? cookie) = await UnlockAsync(Users.Alice, "/docs/vault", Secret);
        Passwords.Forget(Vault);

        HttpResponseMessage asked = await PostWithCookieAsync(Users.Alice, "/docs/vault?rename=vault2", cookie!);

        await AssertPasswordRequired("/docs/vault", asked);
        await AssertRefusedAsync(HttpStatusCode.Forbidden, asked, archive);
    }

    [Fact]
    public async Task One_in_it_with_a_password_of_its_own_is_asked_for_by_its_address()
    {
        byte[] archive = await ZippedVaultWithInnerAsync(innerPassword: Secret);
        (_, string? cookie) = await UnlockAsync(Users.Alice, "/docs/vault/inner", Secret);
        Assert.True(await FolderZipper.ZipAsync(Vault));
        Passwords.Forget(Path.Combine(App.Services.GetRequiredService<ArchiveSettingsResolver>().UnzippedDirectoryOf(Vault), "inner"));
        _unzipped = 0;
        archive = await File.ReadAllBytesAsync(ArchivedFolders.ArchiveFileOf(Vault)!, Cancellation);

        HttpResponseMessage asked = await PostWithCookieAsync(Users.Alice, "/docs/vault?rename=vault2", cookie!);
        await AssertPasswordRequired("/docs/vault/inner", asked);
        await AssertRefusedAsync(HttpStatusCode.Forbidden, asked, archive);

        // The page sends it again once the password is typed
        await AssertStatus(HttpStatusCode.OK, await WithPasswordAsync(Users.Alice, HttpMethod.Post, "/docs/vault?rename=vault2", Secret));
        AssertNothingUnzipped();
        Assert.Equal(archive, await File.ReadAllBytesAsync(Tree.Physical("docs/vault2/_.7z"), Cancellation));
    }

    [Fact]
    public async Task One_in_an_encrypted_one_is_checked_and_nothing_of_it_stays_on_the_disk()
    {
        byte[] archive = await ZippedVaultWithInnerAsync(password: Secret,
            changeInner: copy => Write(copy, "below/.perms.json", Cfg.PermsText(Cfg.Perms(inherit: false))));

        await AssertRefusedAsync(HttpStatusCode.Forbidden, await WithPasswordAsync(Users.Alice, HttpMethod.Delete, "/docs/vault", Secret), archive,
            "docs/vault/inner/below");
        await AssertStatus(HttpStatusCode.OK, await WithPasswordAsync(Users.Admin, HttpMethod.Delete, "/docs/vault", Secret));
        AssertNothingUnzipped();
    }

    // ---- Until it is done

    [Fact]
    public async Task Until_it_is_done_it_is_not_unzipped_and_then_it_is()
    {
        _ = await ZippedVaultAsync();
        ClaimsPrincipal admin = new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "admin"), new Claim(ClaimTypes.Role, "admin")], "test"));
        using WorkProgress work = WorkProgress.Unseen(TestContext.Current.CancellationToken);
        ZippedContents contents = await App.Services.GetRequiredService<ZippedContentsReader>()
            .ReadAsync(admin, FolderChange.MoveOrRename, [Vault], work);

        Task<string?> unzipping = FolderUnzipper.Unzip(Vault).Finished;
        await Task.Delay(300, Cancellation);
        Assert.False(unzipping.IsCompleted);

        contents.Dispose();
        Assert.Null(await unzipping);
        Assert.NotNull(Archives.MountedAt(Vault));
    }

    [Fact]
    public async Task Damaged_it_stays_and_is_found_to_need_attention()
    {
        _ = await ZippedVaultAsync();
        await File.WriteAllBytesAsync(Path.Combine(Vault, "_.7z"), [1, 2, 3], Cancellation);

        await AssertRefusedAsync(HttpStatusCode.Conflict, await TakeAsync(Users.Alice, "rename"), [1, 2, 3], "/docs/vault needs attention");

        Assert.Equal([FolderProblemKind.UnreadableArchive], App.Services.GetRequiredService<FolderProblems>().All.Select(found => found.Problem.Kind));
    }
}
