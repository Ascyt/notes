using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Notes.Features.Configuration;
using Notes.Features.Passwords;

namespace Notes.Tests.Integration.Configuration;

/// <summary>
/// Who isn't an admin, but is given the configuration (<c>configAllow</c>, <c>configReadonly</c>): what of it they are shown, and what saving it
/// may do (security specification, Config).
/// </summary>
public sealed class ConfigForUsersTests : IntegrationTest
{
    private static readonly string Hash = PasswordHashing.Hash("letter", 4);

    /// <summary>
    /// <c>shared/</c>: alice may change its configuration, bob (and anyone else) may see it. Alice may not read hidden.md, may only see the
    /// configuration of seen.md, and unlisted.md isn't listed for her.
    /// </summary>
    public ConfigForUsersTests(NotesAppFactory app) : base(app)
    {
        foreach (string name in new[] { "open.md", "hidden.md", "seen.md", "unlisted.md", "sub/x.md" })
            Tree.File("shared/" + name, name);
        Tree.Perms("shared", Cfg.PermsText(Cfg.Perms(configAllow: ["u:alice"], configReadonly: ["a"]),
            ("hidden.md", Cfg.Perms(rwDeny: ["u:alice"])),
            ("seen.md", Cfg.Perms(configReadonly: ["u:alice"])),
            ("unlisted.md", Cfg.Perms(listedDeny: ["u:alice"]))));
        Tree.Config("shared", $$"""
            {
                "version": "{{Cfg.Version}}",
                // formerly {{Hash}}
                "gitignore": false,
                "files": [
                    { "name": "open.md", "passwordHash": null },
                    { "name": "hidden.md", "options": { "pinned": true } }, // the hidden one
                    { "name": "seen.md" },
                    { "name": "unlisted.md" }
                ]
            }
            """.Replace(", \"passwordHash\": null", ""));
    }

    private async Task<string> ShownAsync(TestUser user, string address, string option = "contents")
    {
        HttpResponseMessage response = await Client.GetAsync(user, address);
        await AssertStatus(HttpStatusCode.OK, response);
        Match options = Regex.Match(await BodyOf(response), @"<script type=""application/json""\s+id=""config-editor-options"">(.*?)</script>", RegexOptions.Singleline);
        return JsonDocument.Parse(options.Groups[1].Value).RootElement.GetProperty(option).GetString()!;
    }

    [Fact]
    public async Task The_permissions_stay_for_admins_only()
    {
        foreach (TestUser user in new[] { Users.Alice, Users.Bob, Users.Anonymous })
        {
            string page = await BodyOf(await Client.GetAsync(user, "/shared"));
            Assert.Contains("id=\"config-button\"", page);
            Assert.DoesNotContain("id=\"perms-button\"", page);
            await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(user, "/shared?perms"));
            await AssertStatus(HttpStatusCode.NotFound, await Client.PostAsync(user, "/shared?perms", Cfg.PermsText(Cfg.Perms())));
        }
        Assert.Contains("id=\"perms-button\"", await BodyOf(await Client.GetAsync(Users.Admin, "/shared")));
        Assert.DoesNotContain("id=\"config-button\"", await BodyOf(await Client.GetAsync(Users.Alice, "/docs")));
    }

    [Fact]
    public async Task Who_may_only_see_it_can_not_save_it()
    {
        string before = Tree.Snapshot();

        foreach (TestUser user in new[] { Users.Bob, Users.Anonymous })
        {
            string page = await BodyOf(await Client.GetAsync(user, "/shared?config"));
            Assert.DoesNotContain("id=\"save-button\"", page);
            Assert.DoesNotContain("id=\"config-physical-path\"", page);
            HttpResponseMessage response = await Client.PostAsync(user, "/shared?config", Cfg.Folder());
            Assert.False(response.IsSuccessStatusCode);
        }
        await AssertStatus(HttpStatusCode.Forbidden, await Client.PostAsync(Users.Alice, "/shared/seen.md?config", "{}"));

        Assert.Equal(before, Tree.Snapshot());
    }

    [Fact]
    public async Task Hashes_of_passwords_are_only_shown_to_who_may_change_it()
    {
        Assert.Contains(Hash, await ShownAsync(Users.Admin, "/shared?config"));
        Assert.Contains(Hash, await ShownAsync(Users.Alice, "/shared?config"));
        string page = await BodyOf(await Client.GetAsync(Users.Bob, "/shared?config"));
        Assert.DoesNotContain(Hash[7..], page);
        Assert.Contains(ConfigText.HiddenHash, await ShownAsync(Users.Bob, "/shared?config"));
    }

    [Fact]
    public async Task Entries_of_files_the_user_may_not_know_of_are_left_out_and_kept_when_it_is_saved()
    {
        string shown = await ShownAsync(Users.Alice, "/shared?config");
        Assert.Equal(["open.md"], ConfigText.FileNames(shown));
        Assert.DoesNotContain("hidden", shown);
        Assert.Equal(["open.md"], ConfigText.FileNames(await ShownAsync(Users.Alice, "/shared?config", "defaultContents")));

        HttpResponseMessage response = await Client.PostAsync(Users.Alice, "/shared?config", shown.Replace("\"gitignore\": false", "\"gitignore\": true"));

        await AssertStatus(HttpStatusCode.OK, response);
        Assert.Equal(["open.md"], ConfigText.FileNames(await BodyOf(response)));
        string saved = Tree.ReadConfig("shared")!;
        Assert.Contains("\"gitignore\": true", saved);
        Assert.Contains("// the hidden one", saved);
        Assert.Equal(["hidden.md", "open.md", "seen.md", "unlisted.md"], ConfigText.FileNames(saved)!.Order());
        Assert.False(ConfigParser.ParseFolder(saved, existingFiles: null).Value!.FindFile("hidden.md")!.Options.IsEmpty);
    }

    [Fact]
    public async Task An_entry_for_a_file_that_is_left_out_is_refused_like_one_for_a_file_that_is_not_there()
    {
        string before = Tree.Snapshot();
        string With(string name) => $$"""{ "version": "{{Cfg.Version}}", "gitignore": false, "files": [ { "name": "{{name}}", "password": "x" } ] }""";

        HttpResponseMessage missing = await Client.PostAsync(Users.Alice, "/shared?config", With("missing.md"));
        await AssertStatus(HttpStatusCode.BadRequest, missing);
        foreach (string name in new[] { "hidden.md", "HIDDEN.md", "seen.md", "unlisted.md" })
        {
            HttpResponseMessage response = await Client.PostAsync(Users.Alice, "/shared?config", With(name));
            await AssertStatus(HttpStatusCode.BadRequest, response);
            Assert.Equal((await BodyOf(missing)).Replace("missing.md", name), await BodyOf(response));
        }

        Assert.Equal(before, Tree.Snapshot());
    }

    [Fact]
    public async Task An_entry_of_a_file_that_is_gone_does_not_keep_the_user_from_saving()
    {
        File.Delete(Tree.Physical("shared/hidden.md"));

        HttpResponseMessage response = await Client.PostAsync(Users.Alice, "/shared?config", await ShownAsync(Users.Alice, "/shared?config"));

        await AssertStatus(HttpStatusCode.OK, response);
        Assert.Contains("hidden.md", Tree.ReadConfig("shared"));
    }

    [Fact]
    public async Task A_file_locked_by_a_password_is_left_out_and_keeps_it()
    {
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/shared/open.md?config", """{ "password": "pencil" }"""));

        Assert.Empty(ConfigText.FileNames(await ShownAsync(Users.Alice, "/shared?config"))!);
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/shared?config", Cfg.Folder()));

        Assert.NotNull(ConfigParser.ParseFolder(Tree.ReadConfig("shared")!, existingFiles: null).Value!.FindFile("open.md")!.PasswordHash);
    }

    [Fact]
    public async Task On_lowest_level_needs_the_configuration_of_every_folder_below()
    {
        string lowest = Cfg.Folder().Replace("\"enabled\": false", "\"enabled\": true, \"onLowestLevel\": true");
        Assert.Contains("onLowestLevel", lowest);
        Tree.Perms("shared/sub", Cfg.PermsText(Cfg.Perms(configReadonly: ["u:alice"])));
        string before = Tree.Snapshot();

        HttpResponseMessage response = await Client.PostAsync(Users.Alice, "/shared?config", lowest);

        await AssertStatus(HttpStatusCode.Forbidden, response);
        Assert.DoesNotContain("sub", await BodyOf(response));
        Assert.Equal(before, Tree.Snapshot());

        Tree.Perms("shared/sub", Cfg.PermsText(Cfg.Perms()));
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, "/shared?config", lowest));
    }
}
