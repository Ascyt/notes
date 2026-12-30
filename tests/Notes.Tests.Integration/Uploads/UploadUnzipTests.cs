using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Components.Archive;
using Notes.Features.Components.Download;
using Notes.Features.Components.Upload;
using Notes.Features.OwnFiles;

namespace Notes.Tests.Integration.Uploads;

/// <summary>
/// Unzipping an uploaded archive (<c>&amp;unzip</c>): it is uploaded as a file, which is then unzipped in the background into a new folder named
/// after it (<see cref="UploadedArchiveUnzipper"/>), which the pages are told about (the live message of <see cref="UploadUnzipLiveUpdates"/>).
/// Each test has an app of its own.
/// </summary>
public sealed class UploadUnzipTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    private const string Secret = "zip secret";

    private LiveClient? _page;

    public async ValueTask DisposeAsync()
    {
        if (_page is not null)
            await _page.DisposeAsync();
        await App.DisposeAsync();
    }

    /// <summary>An archive of the files (path in it, contents), in the format, encrypted with the password if there is one.</summary>
    private static async Task<byte[]> ArchiveOf(ArchiveFormat format, string? password, params (string Path, string Contents)[] files)
    {
        // (Each path by its parts: one part is a file, more a folder with what is in it)
        static ZipFolderEntry FolderOf(string name, List<(string[] Parts, string Contents)> inside) => new(name, () =>
            [.. inside.GroupBy(file => file.Parts[0]).Select(group => group.First() is { Parts.Length: 1 } file
                ? (ZipEntry)new ZipFileEntry(group.Key, DateTimeOffset.UtcNow, () => new MemoryStream(Encoding.UTF8.GetBytes(file.Contents)))
                : FolderOf(group.Key, [.. group.Select(file => (file.Parts[1..], file.Contents))]))]);
        ZipFolderEntry root = FolderOf("", [.. files.Select(file => (file.Path.Split('/'), file.Contents))]);

        string target = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + (format == ArchiveFormat.Zip ? ".zip" : ".7z"));
        try
        {
            await ArchiveWriter.WriteAsync(root, new ArchiveOptions(format,
                format == ArchiveFormat.Zip ? ArchiveCompression.Store : ArchiveCompression.Min, password), target, Notes.Features.Helpers.WorkProgress.Unseen());
            return await File.ReadAllBytesAsync(target);
        }
        finally
        {
            File.Delete(target);
        }
    }

    private async Task<string> StartAsync()
        => await BodyOf(await Client.PostAsync(Users.Alice, "/docs?upload=start"));

    /// <summary>The whole archive as the one (last) chunk, to be unzipped.</summary>
    /// <param name="settings">Which of the app's own files are to come in, if anything is said about it.</param>
    private async Task<HttpResponseMessage> UploadToUnzipAsync(string id, string name, byte[] bytes, string? settings = null, TestUser? user = null)
        => await Client.PostBytesAsync(user ?? Users.Alice, $"/docs?upload={id}&name={Uri.EscapeDataString(name)}&offset=0&last&unzip"
            + (settings is null ? "" : "&settings=" + settings), bytes);

    /// <summary>Uploads it to be unzipped, and waits until that ended: how it ended, as a page of Alice is told.</summary>
    private async Task<JsonNode> UploadAndUnzipAsync(string name, byte[] bytes, string? settings = null, TestUser? user = null)
    {
        string id = await BodyOf(await Client.PostAsync(user ?? Users.Alice, "/docs?upload=start"));
        HttpResponseMessage uploaded = await UploadToUnzipAsync(id, name, bytes, settings, user);
        await AssertStatus(HttpStatusCode.OK, uploaded);
        Assert.Equal("docs/" + name, await BodyOf(uploaded));
        return await UnzippingEndedAsync(name);
    }

    /// <summary>What a page of Alice is told last about the uploaded archives being unzipped, once the condition holds for it.</summary>
    private async Task<JsonArray> UnzipsAsync(Func<JsonArray, bool> until)
    {
        _page ??= await LiveClient.ConnectAsync(App, Users.Alice, [UploadUnzipLiveUpdates.MessageName], Cancellation);
        JsonElement sent = await _page.WaitForAsync(UploadUnzipLiveUpdates.MessageName,
            list => until(JsonNode.Parse(list.GetRawText())!.AsArray()), Cancellation);
        return JsonNode.Parse(sent.GetRawText())!.AsArray();
    }

    private static JsonNode? Of(JsonArray unzips, string name)
        => unzips.FirstOrDefault(unzip => (string?)unzip!["name"] == name && (string?)unzip["directory"] == "/docs");

    private async Task<JsonNode> UnzippingEndedAsync(string name)
        => Of(await UnzipsAsync(list => Of(list, name) is { } unzip && (string?)unzip["state"] != "unzipping"), name)!;

    private static async Task<JsonNode> JsonOf(HttpResponseMessage response)
    {
        await AssertStatus(HttpStatusCode.OK, response);
        return JsonNode.Parse(await BodyOf(response))!;
    }

    [Theory]
    [InlineData(ArchiveFormat.Zip)]
    [InlineData(ArchiveFormat.SevenZip)]
    public async Task It_is_uploaded_as_a_file_then_unzipped_into_a_new_folder_named_after_it(ArchiveFormat format)
    {
        string name = format == ArchiveFormat.Zip ? "photos.zip" : "photos.7z";
        byte[] archive = await ArchiveOf(format, null, ("a.md", "A"), ("deeper/b.md", "B"));

        JsonNode ended = await UploadAndUnzipAsync(name, archive);

        Assert.Equal("unzipped", (string)ended["state"]!);
        Assert.Equal("docs/photos", (string)ended["folder"]!);
        Assert.Equal("A", Tree.Read("docs/photos/a.md"));
        Assert.Equal("B", Tree.Read("docs/photos/deeper/b.md"));
        Assert.False(Tree.Exists("docs/" + name));
        Assert.DoesNotContain(name, Tree.ReadConfig("docs") ?? "");
    }

    [Fact]
    public async Task The_definition_of_a_list_comes_along_but_no_settings()
    {
        string definition = ListDefinitions.Of("\"born\": \"line\"");
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, ("people/john.md", "A"), ("people/" + ListDefinitions.FileName, definition),
            ("people/.config.json", Cfg.Folder()), ("other/b.md", "B"));

        Assert.Equal("unzipped", (string)(await UploadAndUnzipAsync("all.zip", archive))["state"]!);

        Assert.Equal(definition, Tree.Read("docs/all/people/" + ListDefinitions.FileName));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs/all/people?listdef"));
        Assert.DoesNotContain("password", Tree.ReadConfig("docs/all/people") ?? "");
    }

    [Fact]
    public async Task Keywords_do_not_come_in_where_nothing_was_said_about_them()
    {
        Tree.Perms("docs", Cfg.PermsText(Cfg.Perms(keywordsAllow: ["u:alice"])));
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, (".keywords.json", Cfg.Keywords("\"keywords\": [{ \"name\": \"@in\" }]")), ("a.md", "A"),
            ("sub/.keywords.json", Cfg.Keywords("\"keywords\": [{ \"name\": \"@in\" }]")), ("sub/b.md", "B"));

        JsonNode ended = await UploadAndUnzipAsync("with-keywords.zip", archive);

        Assert.Equal(2, (int)ended["leftOut"]!);
        Assert.Equal("B", Tree.Read("docs/with-keywords/sub/b.md"));
        Assert.Null(Tree.ReadKeywords("docs/with-keywords"));
        Assert.Null(Tree.ReadKeywords("docs/with-keywords/sub"));
    }

    private const string SomeKeywords = "\"keywords\": [{ \"name\": \"@in\" }]";

    private void LetAliceChange(bool keywords = false, bool config = false)
        => Tree.Perms("docs", Cfg.PermsText(Cfg.Perms(keywordsAllow: keywords ? ["u:alice"] : null, configAllow: config ? ["u:alice"] : null)));

    [Fact]
    public async Task Chosen_keywords_come_in_for_who_may_change_them()
    {
        LetAliceChange(keywords: true);
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, (".keywords.json", Cfg.Keywords(SomeKeywords)), ("a.md", "A"),
            ("sub/.keywords.json", Cfg.Keywords(SomeKeywords)), ("sub/b.md", "B"));

        JsonNode ended = await UploadAndUnzipAsync("with-keywords.zip", archive, ".keywords.json");

        Assert.Equal("unzipped", (string)ended["state"]!);
        Assert.Equal(0, (int)ended["leftOut"]!);
        Assert.Empty(ended["ownFilesLeftOut"]!.AsArray());
        Assert.Contains("@in", Tree.ReadKeywords("docs/with-keywords"));
        Assert.Contains("@in", Tree.ReadKeywords("docs/with-keywords/sub"));
        // (Known at once, not only after a rescan)
        Assert.Contains("@in", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/with-keywords?keywords")));
    }

    [Theory]
    [InlineData(".keywords.json")]
    [InlineData(".config.json")]
    [InlineData(".perms.json")]
    [InlineData(".listdef.json,.perms.json")]
    public async Task Choosing_what_the_user_may_not_change_is_refused_before_anything_is_stored(string settings)
    {
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, ("a.md", "A"));

        HttpResponseMessage refused = await UploadToUnzipAsync(await StartAsync(), "x.zip", archive, settings);

        await AssertStatus(HttpStatusCode.Forbidden, refused);
        Assert.False(Tree.Exists("docs/x.zip"));
        Assert.False(Tree.Exists("docs/x"));
    }

    [Fact]
    public async Task Permissions_are_for_admins_also_where_the_configuration_may_be_changed()
    {
        LetAliceChange(keywords: true, config: true);
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, ("a.md", "A"));

        await AssertStatus(HttpStatusCode.Forbidden, await UploadToUnzipAsync(await StartAsync(), "x.zip", archive, ".perms.json"));
    }

    [Theory]
    [InlineData("a.md")]
    [InlineData(".config.json,nothing.json")]
    public async Task A_name_that_is_none_of_the_apps_files_is_refused(string settings)
        => await AssertStatus(HttpStatusCode.BadRequest, await UploadToUnzipAsync(await StartAsync(), "x.zip",
            await ArchiveOf(ArchiveFormat.Zip, null, ("a.md", "A")), settings));

    [Fact]
    public async Task What_was_not_chosen_is_left_out_without_a_word()
    {
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, ("a.md", "A"), (".keywords.json", Cfg.Keywords(SomeKeywords)),
            (ListDefinitions.FileName, ListDefinitions.Of("\"born\": \"line\"")));

        JsonNode ended = await UploadAndUnzipAsync("none.zip", archive, "");

        Assert.Equal(0, (int)ended["leftOut"]!);
        Assert.Null(Tree.ReadKeywords("docs/none"));
        Assert.False(Tree.Exists("docs/none/" + ListDefinitions.FileName));
    }

    [Fact]
    public async Task A_configuration_comes_in_without_archiving_with_hashed_passwords_and_entries_of_the_files_that_are_there()
    {
        LetAliceChange(config: true);
        string config = $$"""
            {
                "version": "{{Cfg.Version}}", "gitignore": false, "password": null, "archive": { "enabled": true },
                "files": [{ "name": "a.md", "password": "plain secret" }, { "name": "gone.md" }]
            }
            """;
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, (".config.json", config), ("a.md", "A"), ("b.md", "B"));

        JsonNode ended = await UploadAndUnzipAsync("set.zip", archive, ".config.json");

        Assert.True((string)ended["state"]! == "unzipped", (string?)ended["error"]);
        string saved = Tree.ReadConfig("docs/set")!;
        Assert.DoesNotContain("plain secret", saved);
        Assert.DoesNotContain("gone.md", saved);
        Assert.Contains("b.md", saved);
        Assert.True(File.Exists(Tree.Physical("docs/set/a.md")), "the folder is not archived");
        // The password locks the file, and nothing else is closed
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs/set/b.md"));
        Assert.DoesNotContain(">A<", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/set/a.md")));
    }

    [Fact]
    public async Task Permissions_an_admin_brings_in_apply()
    {
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, ("closed/a.md", "A"), ("b.md", "B"),
            ("closed/.perms.json", Cfg.PermsText(Cfg.Perms(inherit: false))));

        JsonNode ended = await UploadAndUnzipAsync("perms.zip", archive, ".perms.json", Users.Admin);

        Assert.Equal(("unzipped", null), ((string)ended["state"]!, (string?)ended["error"]));
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs/perms/b.md"));
        Assert.NotEqual(HttpStatusCode.OK, (await Client.GetAsync(Users.Alice, "/docs/perms/closed/a.md")).StatusCode);
    }

    [Theory]
    [InlineData(".config.json")]
    [InlineData(".perms.json")]
    public async Task One_that_decides_who_may_do_what_and_is_not_valid_stops_all_of_it(string file)
    {
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, ("a.md", "A"), ("sub/" + file, "{ \"nonsense\": 1 }"));

        JsonNode ended = await UploadAndUnzipAsync("bad.zip", archive, file, Users.Admin);

        Assert.Equal("failed", (string)ended["state"]!);
        Assert.Contains("sub/" + file, (string)ended["error"]!);
        Assert.True(Tree.Exists("docs/bad.zip"));
        Assert.False(Tree.Exists("docs/bad"));
    }

    [Fact]
    public async Task Keywords_that_are_not_valid_are_left_out_by_name()
    {
        LetAliceChange(keywords: true);
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, ("a.md", "A"), (".keywords.json", "not json"));

        JsonNode ended = await UploadAndUnzipAsync("bad.zip", archive, ".keywords.json");

        Assert.Equal("unzipped", (string)ended["state"]!);
        Assert.Contains(".keywords.json", (string)Assert.Single(ended["ownFilesLeftOut"]!.AsArray())!);
        Assert.Null(Tree.ReadKeywords("docs/bad"));
    }

    [Theory]
    [InlineData("/vault", false)]
    [InlineData("../../vault", false)]
    [InlineData("/docs/known", true)]
    [InlineData("../other", true)]
    public async Task The_fields_of_a_list_come_only_from_one_the_user_may_open_or_that_comes_in_too(string from, bool comesIn)
    {
        Tree.File("vault/" + ListDefinitions.FileName, ListDefinitions.Of("\"secretField\": \"line\""));
        Tree.File("docs/known/" + ListDefinitions.FileName, ListDefinitions.Of("\"born\": \"line\""));
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, ("people/john.md", "A"), ("people/" + ListDefinitions.FileName, ListDefinitions.From(from)),
            ("other/" + ListDefinitions.FileName, ListDefinitions.Of("\"born\": \"line\"")), ("other/b.md", "B"));

        JsonNode ended = await UploadAndUnzipAsync("lists.zip", archive);

        Assert.Equal("unzipped", (string)ended["state"]!);
        Assert.Equal(comesIn, Tree.Exists("docs/lists/people/" + ListDefinitions.FileName));
        Assert.Equal(comesIn ? 0 : 1, ended["ownFilesLeftOut"]!.AsArray().Count);
    }

    [Fact]
    public void What_was_chosen_outlasts_a_restart_but_not_another_file_of_that_name()
    {
        string archive = Tree.Physical("docs/kept.zip");
        File.WriteAllText(archive, "one");
        UnzipChoices AsAfterARestart() => ActivatorUtilities.CreateInstance<UnzipChoices>(App.Services);
        AsAfterARestart().Keep(archive, new UnzipChoice([OwnFile.Keywords], User: null, Unlocks: null));

        Assert.Equal([OwnFile.Keywords], AsAfterARestart().Of(archive)!.OwnFiles!);
        File.WriteAllText(archive, "another");
        Assert.Null(AsAfterARestart().Of(archive));
        AsAfterARestart().Forget(archive);
        File.WriteAllText(archive, "one");
        Assert.Null(AsAfterARestart().Of(archive));
    }

    [Fact]
    public async Task What_was_chosen_can_not_be_said_by_the_configuration_of_the_folder()
    {
        // (An archive that waits to be unzipped, without anything known about it, as after its record was lost)
        File.WriteAllBytes(Tree.Physical("docs/later.zip"),
            await ArchiveOf(ArchiveFormat.Zip, null, ("a.md", "A"), (".perms.json", Cfg.PermsText(Cfg.Perms()))));
        Tree.Config("docs", Notes.Features.Configuration.ConfigText.SetFileProperty(Cfg.Folder(), "later.zip",
            Notes.Features.Configuration.ConfigParser.UnzipPendingKey, "true")!);

        _ = await Client.GetAsync(Users.Alice, "/docs");

        Assert.Equal(1, (int)(await UnzippingEndedAsync("later.zip"))["leftOut"]!);
        Assert.False(Tree.Exists("docs/later/.perms.json"));
    }

    [Theory]
    [InlineData(ArchiveFormat.Zip)]
    [InlineData(ArchiveFormat.SevenZip)]
    public async Task What_is_in_an_archive_is_told_from_its_two_ends(ArchiveFormat format)
    {
        // (Contents that can't be compressed, so that its index is far from its start)
        string noise = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(200_000));
        byte[] archive = await ArchiveOf(format, null, ("a.md", noise), ("sub/.keywords.json", Cfg.Keywords(SomeKeywords)), ("sub/.perms.json", "{}"));
        string name = format == ArchiveFormat.Zip ? "x.zip" : "x.7z";

        // Too little of it is answered with what it takes, and that is enough
        JsonNode first = await LookAsync(name, archive, archive.Length - 10);
        long from = (long)first["from"]!;
        Assert.InRange(from, 1, archive.Length - 11);
        for (int i = 0; i < 5 && first["from"] is { } needed; i++)
            first = await LookAsync(name, archive, (int)(from = (long)needed));

        Assert.Equal([".keywords.json", ".perms.json"], first["ownFiles"]!.AsArray().Select(file => (string)file!).Order());
        Assert.True(from > archive.Length / 2, $"needed all from {from} of {archive.Length}");
    }

    [Fact]
    public async Task Nothing_is_in_what_is_no_archive_or_encrypted()
    {
        byte[] noArchive = [.. Enumerable.Repeat((byte)'x', 500)];
        Assert.Empty((await LookAsync("x.zip", noArchive, 32))["ownFiles"]!.AsArray());
        byte[] encrypted = await ArchiveOf(ArchiveFormat.SevenZip, Secret, (".keywords.json", "{}"));
        Assert.Empty((await LookAsync("x.7z", encrypted, 32))["ownFiles"]!.AsArray());
    }

    [Fact]
    public async Task Parts_that_do_not_fit_the_size_are_refused()
    {
        await AssertStatus(HttpStatusCode.BadRequest,
            await Client.PostBytesAsync(Users.Alice, "/docs?upload=settings&name=x.zip&size=1000&from=900", new byte[50]));
        await AssertStatus(HttpStatusCode.BadRequest,
            await Client.PostBytesAsync(Users.Alice, "/docs?upload=settings&name=x.zip&size=100&from=900", new byte[50]));
        await AssertStatus(HttpStatusCode.RequestEntityTooLarge,
            await Client.PostBytesAsync(Users.Alice, "/docs?upload=settings&name=x.zip&size=100000000&from=32", new byte[50]));
    }

    private async Task<JsonNode> LookAsync(string name, byte[] archive, int from)
        => await JsonOf(await Client.PostBytesAsync(Users.Alice, $"/docs?upload=settings&name={name}&size={archive.Length}&from={from}",
            [.. archive[..32], .. archive[from..]]));

    [Fact]
    public async Task One_folder_around_all_of_it_is_left_out()
    {
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, ("photos/a.md", "A"), ("photos/deeper/b.md", "B"));

        _ = await UploadAndUnzipAsync("photos.zip", archive);

        Assert.Equal("A", Tree.Read("docs/photos/a.md"));
        Assert.Equal("B", Tree.Read("docs/photos/deeper/b.md"));
        Assert.False(Tree.Exists("docs/photos/photos"));
    }

    [Fact]
    public async Task A_taken_name_gets_a_number()
    {
        Tree.File("docs/photos/old.md", "old");
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, ("a.md", "A"));

        JsonNode ended = await UploadAndUnzipAsync("photos.zip", archive);

        Assert.Equal("docs/photos (1)", (string)ended["folder"]!);
        Assert.Equal("old", Tree.Read("docs/photos/old.md"));
        Assert.Equal("A", Tree.Read("docs/photos (1)/a.md"));
    }

    [Fact]
    public async Task Configurations_and_archives_of_archived_folders_in_it_are_left_out()
    {
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, ("a.md", "A"), (".config.json", "{}"), ("vault/_.7z", "x"),
            ("vault/.config.json", "{}"));

        JsonNode ended = await UploadAndUnzipAsync("with-configs.zip", archive);

        Assert.Equal(3, (int)ended["leftOut"]!);
        Assert.Equal("A", Tree.Read("docs/with-configs/a.md"));
        Assert.False(Tree.Exists("docs/with-configs/.config.json"));
        Assert.False(Tree.Exists("docs/with-configs/vault/_.7z"));
    }

    [Theory]
    [InlineData(ArchiveFormat.Zip)]
    [InlineData(ArchiveFormat.SevenZip)]
    public async Task An_encrypted_one_stays_a_file_and_its_entry_says_why(ArchiveFormat format)
    {
        string name = format == ArchiveFormat.Zip ? "secret.zip" : "secret.7z";
        byte[] archive = await ArchiveOf(format, Secret, ("a.md", "A"));

        JsonNode ended = await UploadAndUnzipAsync(name, archive);

        Assert.Equal("failed", (string)ended["state"]!);
        Assert.Contains("encrypted", (string)ended["error"]!);
        Assert.Equal(archive, File.ReadAllBytes(Tree.Physical("docs/" + name)));
        Assert.False(Tree.Exists("docs/secret"));
        Assert.Contains("unzipError", Tree.ReadConfig("docs"));
        // The listing marks it
        Assert.Contains("data-unzip-failed", await BodyOf(await Client.GetAsync(Users.Alice, "/docs")));
    }

    [Fact]
    public async Task A_damaged_one_stays_a_file_and_its_entry_says_why()
    {
        JsonNode ended = await UploadAndUnzipAsync("broken.zip", "not a zip at all"u8.ToArray());

        Assert.Equal("failed", (string)ended["state"]!);
        Assert.Contains("damaged", (string)ended["error"]!);
        Assert.True(Tree.Exists("docs/broken.zip"));
        Assert.False(Tree.Exists("docs/broken"));
    }

    [Fact]
    public async Task One_that_breaks_the_limits_stays_a_file()
    {
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, ("../evil.md", "x"), ("a.md", "A"));

        JsonNode ended = await UploadAndUnzipAsync("evil.zip", archive);

        Assert.Equal("failed", (string)ended["state"]!);
        Assert.True(Tree.Exists("docs/evil.zip"));
        Assert.False(Tree.Exists("docs/evil"));
        Assert.False(Tree.Exists("evil.md"));
    }

    [Fact]
    public async Task Without_unzip_an_archive_is_a_file_like_any_other()
    {
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, ("a.md", "A"));

        HttpResponseMessage uploaded = await Client.PostBytesAsync(Users.Alice, $"/docs?upload={await StartAsync()}&name=plain.zip&offset=0&last",
            archive);

        await AssertStatus(HttpStatusCode.OK, uploaded);
        Assert.True(Tree.Exists("docs/plain.zip"));
        Assert.Null(Of(await UnzipsAsync(_ => true), "plain.zip"));
        Assert.False(Tree.Exists("docs/plain"));
    }

    [Fact]
    public async Task Unzip_means_nothing_for_a_file_that_is_no_archive()
    {
        HttpResponseMessage uploaded = await UploadToUnzipAsync(await StartAsync(), "notes.md", "text"u8.ToArray());

        await AssertStatus(HttpStatusCode.OK, uploaded);
        Assert.Equal("text", Tree.Read("docs/notes.md"));
        Assert.DoesNotContain("unzipPending", Tree.ReadConfig("docs") ?? "");
    }

    [Fact]
    public async Task Who_may_not_create_here_gets_nothing_unzipped()
    {
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, ("a.md", "A"));
        string id = await BodyOf(await Client.PostAsync(Users.Bob, "/docs?upload=start"));

        HttpResponseMessage refused = await Client.PostBytesAsync(Users.Bob, $"/docs?upload={id}&name=x.zip&offset=0&last&unzip", archive);

        await AssertStatus(HttpStatusCode.Forbidden, refused);
        Assert.False(Tree.Exists("docs/x"));
    }

    [Fact]
    public async Task Where_the_folder_may_not_be_made_the_archive_is_refused_before_it_is_sent()
    {
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(), ("photos", Cfg.Perms(cdDeny: ["g:team"]))));
        byte[] archive = await ArchiveOf(ArchiveFormat.Zip, null, ("a.md", "A"));

        HttpResponseMessage refused = await UploadToUnzipAsync(await StartAsync(), "photos.zip", archive);

        await AssertStatus(HttpStatusCode.Forbidden, refused);
        Assert.Contains("photos", await BodyOf(refused));
    }

    [Fact]
    public async Task One_that_was_to_be_unzipped_when_the_app_stopped_is_unzipped_once_its_folder_is_listed()
    {
        // As the app leaves it: in place, and its entry says it is to be unzipped (nothing runs for it after a restart)
        File.WriteAllBytes(Tree.Physical("docs/later.zip"), await ArchiveOf(ArchiveFormat.Zip, null, ("a.md", "A")));
        Tree.Config("docs", Cfg.Folder());
        string config = Tree.ReadConfig("docs")!;
        Tree.Config("docs", Notes.Features.Configuration.ConfigText.SetFileProperty(config, "later.zip",
            Notes.Features.Configuration.ConfigParser.UnzipPendingKey, "true")!);

        string listing = await BodyOf(await Client.GetAsync(Users.Alice, "/docs"));
        Assert.Contains("data-unzipping-name=\"later.zip\"", listing);

        Assert.Equal("unzipped", (string)(await UnzippingEndedAsync("later.zip"))["state"]!);
        Assert.Equal("A", Tree.Read("docs/later/a.md"));
    }

    [Fact]
    public async Task The_hashes_of_a_file_are_those_of_its_pieces()
    {
        const int piece = 1024 * 1024;
        byte[] contents = new byte[piece * 2 + 5];
        Random.Shared.NextBytes(contents);
        File.WriteAllBytes(Tree.Physical("docs/big.bin"), contents);

        JsonNode answer = await JsonOf(await Client.GetAsync(Users.Alice, $"/docs?hashes=big.bin&size={contents.Length}&piece={piece}"));

        string[] expected = [.. contents.Chunk(piece).Select(chunk => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(chunk)))];
        Assert.Equal(expected, answer["hashes"]!.AsArray().Select(hash => (string)hash!));
        // Another size, or no such file: nothing to compare with
        Assert.Null((await JsonOf(await Client.GetAsync(Users.Alice, $"/docs?hashes=big.bin&size=3&piece={piece}")))["hashes"]);
        Assert.Null((await JsonOf(await Client.GetAsync(Users.Alice, $"/docs?hashes=nothing.bin&size=3&piece={piece}")))["hashes"]);
    }

    [Fact]
    public async Task The_hashes_of_a_file_are_not_told_to_whoever_may_not_read_it()
    {
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(), ("a.md", Cfg.Perms(inherit: false))));
        long size = new FileInfo(Tree.Physical("docs/a.md")).Length;

        JsonNode answer = await JsonOf(await Client.GetAsync(Users.Alice, $"/docs?hashes=a.md&size={size}&piece={1024 * 1024}"));

        Assert.Null(answer["hashes"]);
    }
}
