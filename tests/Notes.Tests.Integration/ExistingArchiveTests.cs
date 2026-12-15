using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.ZippedFolders;

namespace Notes.Tests.Integration;

/// <summary>
/// Saving the configuration of a directory that has an archive already, put there on the server (docs/development/storage-operations.md,
/// Passwords and existing archives): it is taken as it is if it can be opened, and nothing is saved otherwise. Each test has an app of its own.
/// </summary>
public sealed class ExistingArchiveTests() : PasswordTest(new NotesAppFactory()), IAsyncDisposable
{
    private const string Secret = "geheim 🔑";

    public async ValueTask DisposeAsync() => await App.DisposeAsync();

    private ArchivedFolders Archives => App.Services.GetRequiredService<ArchivedFolders>();
    private FolderZipper FolderZipper => App.Services.GetRequiredService<FolderZipper>();

    private static string ConfigOf(JsonObject? archive, string? password = null, string[]? files = null)
    {
        JsonObject config = JsonNode.Parse(Cfg.Folder(Cfg.Perms()))!.AsObject();
        if (password is not null)
            config["password"] = password;
        if (archive is not null)
            config["archive"] = archive;
        if (files is not null)
            config["files"] = new JsonArray([.. files.Select(file => (JsonNode)new JsonObject { ["name"] = file, ["perms"] = new JsonObject { ["inherit"] = true } })]);
        return config.ToJsonString();
    }

    private static JsonObject Archived(bool encrypted, bool onLowestLevel = false)
        => new() { ["enabled"] = true, ["encrypted"] = encrypted, ["onLowestLevel"] = onLowestLevel };

    private Task<HttpResponseMessage> SaveAsync(string address, string config)
        => Client.PostAsync(Users.Admin, address + "?config", config);

    private JsonObject SavedConfig(string path)
        => JsonNode.Parse(File.ReadAllText(Tree.Physical(path + "/.config.json")))!.AsObject();

    /// <summary>An archive of a directory with <c>note.md</c>, encrypted if there is a password, at <paramref name="path"/> (with nothing else).</summary>
    private async Task PutArchiveAsync(string path, string? password)
    {
        string source = "made-" + Guid.NewGuid().ToString("N")[..8];
        Tree.File($"{source}/note.md", "inside " + path);
        await AssertStatus(HttpStatusCode.OK, await SaveAsync("/" + source, ConfigOf(Archived(password is not null), password)));
        Assert.True(await FolderZipper.ZipAsync(Tree.Physical(source)));
        _ = Directory.CreateDirectory(Tree.Physical(path));
        File.Copy(Tree.Physical($"{source}/_.7z"), Tree.Physical($"{path}/_.7z"));
    }

    private async Task AssertOpensAsync(string address, string? password, string expected)
    {
        for (int tries = 0; ; tries++)
        {
            HttpResponseMessage response = password is null
                ? await Client.GetAsync(Users.Alice, address + "?download")
                : await GetWithPasswordAsync(Users.Alice, address + "?download", password);
            if (response.StatusCode == HttpStatusCode.ServiceUnavailable && tries < 50)
            {
                await Task.Delay(200, Cancellation);
                continue;
            }
            await AssertStatus(HttpStatusCode.OK, response);
            Assert.Equal(expected, await BodyOf(response));
            return;
        }
    }

    [Fact]
    public async Task An_encrypted_one_is_taken_as_it_is_with_its_password()
    {
        await PutArchiveAsync("docs/vault", Secret);
        byte[] archive = await File.ReadAllBytesAsync(Tree.Physical("docs/vault/_.7z"), Cancellation);

        // (The entries are of the files in the archive, which are checked once it is unzipped)
        await AssertStatus(HttpStatusCode.OK, await SaveAsync("/docs/vault", ConfigOf(Archived(true), Secret, files: ["note.md"])));

        Assert.Equal(ArchiveState.Zipped, Archives.ArchiveStateOf(Tree.Physical("docs/vault")));
        Assert.Equal(archive, await File.ReadAllBytesAsync(Tree.Physical("docs/vault/_.7z"), Cancellation));
        await AssertOpensAsync("/docs/vault/note.md", Secret, "inside docs/vault");
    }

    [Fact]
    public async Task With_another_password_or_without_encryption_nothing_is_saved()
    {
        await PutArchiveAsync("docs/vault", Secret);

        HttpResponseMessage wrong = await SaveAsync("/docs/vault", ConfigOf(Archived(true), "another"));
        HttpResponseMessage unencrypted = await SaveAsync("/docs/vault", ConfigOf(Archived(false)));

        await AssertStatus(HttpStatusCode.BadRequest, wrong);
        Assert.Contains("'docs/vault'", await BodyOf(wrong));
        await AssertStatus(HttpStatusCode.BadRequest, unencrypted);
        Assert.Contains("encrypted to true", await BodyOf(unencrypted));
        Assert.False(File.Exists(Tree.Physical("docs/vault/.config.json")));
        Assert.True(File.Exists(Tree.Physical("docs/vault/_.7z")));
    }

    [Fact]
    public async Task One_that_is_not_encrypted_is_taken_too()
    {
        await PutArchiveAsync("docs/plain", password: null);

        await AssertStatus(HttpStatusCode.OK, await SaveAsync("/docs/plain", ConfigOf(Archived(false))));

        Assert.Equal(ArchiveState.Zipped, Archives.ArchiveStateOf(Tree.Physical("docs/plain")));
        await AssertOpensAsync("/docs/plain/note.md", null, "inside docs/plain");
    }

    [Fact]
    public async Task It_gets_no_entry_where_archiving_is_not_turned_on()
    {
        await PutArchiveAsync("docs/mixed", password: null);
        Tree.File("docs/mixed/other.md", "beside it");

        await AssertStatus(HttpStatusCode.OK, await SaveAsync("/docs/mixed", ConfigOf(archive: null)));

        Assert.Equal(["other.md"], SavedConfig("docs/mixed")["files"]!.AsArray().Select(file => file!["name"]!.GetValue<string>()));
        Assert.Equal("beside it", await File.ReadAllTextAsync(Tree.Physical("docs/mixed/other.md"), Cancellation));
    }

    [Fact]
    public async Task With_onLowestLevel_those_that_do_not_open_are_listed()
    {
        await PutArchiveAsync("docs/media/right", Secret);
        await PutArchiveAsync("docs/media/wrong", "another");

        HttpResponseMessage refused = await SaveAsync("/docs/media", ConfigOf(Archived(true, onLowestLevel: true), Secret));

        await AssertStatus(HttpStatusCode.BadRequest, refused);
        Assert.Contains("'docs/media/wrong'", await BodyOf(refused));
        Assert.DoesNotContain("'docs/media/right'", await BodyOf(refused));
    }

    /// <summary>docs/vault archived with the password, zipped; saving its configuration afterwards is done unlocked with it.</summary>
    private async Task<Func<string, Task<HttpResponseMessage>>> ZippedVaultAsync()
    {
        await PutArchiveAsync("docs/vault", Secret);
        await AssertStatus(HttpStatusCode.OK, await SaveAsync("/docs/vault", ConfigOf(Archived(true), Secret)));
        (_, string? cookie) = await UnlockAsync(Users.Admin, "/docs/vault", Secret);
        AntiforgeryTokens tokens = App.TokensFor(Users.Admin);
        return config => Client.SendAsync(Users.Admin, HttpMethod.Post, "/docs/vault?config", new StringContent(config), antiforgery: false,
            headers: new Dictionary<string, string> { ["Cookie"] = cookie + "; " + tokens.Cookie, [tokens.HeaderName] = tokens.RequestToken });
    }

    [Fact]
    public async Task The_same_password_typed_again_unzips_nothing_and_keeps_its_hash()
    {
        Func<string, Task<HttpResponseMessage>> saveUnlocked = await ZippedVaultAsync();
        string hash = SavedConfig("docs/vault")["passwordHash"]!.GetValue<string>();

        await AssertStatus(HttpStatusCode.OK, await saveUnlocked(ConfigOf(Archived(true), Secret)));

        Assert.Equal(hash, SavedConfig("docs/vault")["passwordHash"]!.GetValue<string>());
        Assert.Equal(ArchiveState.Zipped, Archives.ArchiveStateOf(Tree.Physical("docs/vault")));
    }

    [Fact]
    public async Task A_new_password_that_an_archive_put_there_has_already_unzips_nothing()
    {
        Func<string, Task<HttpResponseMessage>> saveUnlocked = await ZippedVaultAsync();
        await PutArchiveAsync("docs/other", "another");
        File.Copy(Tree.Physical("docs/other/_.7z"), Tree.Physical("docs/vault/_.7z"), overwrite: true);

        // (Neither the folder's password nor this one opens it)
        await AssertStatus(HttpStatusCode.BadRequest, await saveUnlocked(ConfigOf(Archived(true), "a third one")));
        await AssertStatus(HttpStatusCode.OK, await saveUnlocked(ConfigOf(Archived(true), "another")));

        Assert.Equal(ArchiveState.Zipped, Archives.ArchiveStateOf(Tree.Physical("docs/vault")));
        await AssertOpensAsync("/docs/vault/note.md", "another", "inside docs/other");
    }
}
