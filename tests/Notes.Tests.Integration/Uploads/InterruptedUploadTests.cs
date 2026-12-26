using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Components.Upload;
using Notes.Features.Helpers;
using Notes.Features.ZippedFolders;
using Notes.Tests.Integration.Passwords;

namespace Notes.Tests.Integration.Uploads;

/// <summary>
/// Uploads whose requests are cut off, sent again, or take longer than a proxy waits (docs/development/storage-operations.md, Uploads).
/// </summary>
public sealed class InterruptedUploadTests() : PasswordTest(new NotesAppFactory()), IAsyncDisposable
{
    private sealed record Standing(long Received, bool Placing);

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    public async ValueTask DisposeAsync()
    {
        App.BeforeAccessCheck = null;
        await App.DisposeAsync();
    }

    private async Task<string> StartAsync(string directory = "docs")
        => await BodyOf(await Client.PostAsync(Users.Alice, $"/{directory}?upload=start"));

    private static string PartUrl(string id, string name, long offset, bool last, string directory = "docs", long? size = null)
        => $"/{directory}?upload={id}&name={name}&offset={offset}{(last ? "&last" : "")}{(size is null ? "" : "&size=" + size)}";

    private Task<HttpResponseMessage> PartAsync(string id, string name, long offset, bool last, string contents, long? size = null)
        => Client.PostBytesAsync(Users.Alice, PartUrl(id, name, offset, last, size: size), Encoding.UTF8.GetBytes(contents));

    private Task<HttpResponseMessage> AskAsync(string id, TestUser? user = null) => Client.PostAsync(user ?? Users.Alice, $"/docs?upload={id}&state");

    private static async Task<Standing> StandingOf(HttpResponseMessage response)
    {
        await AssertStatus(HttpStatusCode.Accepted, response);
        return (await response.Content.ReadFromJsonAsync<Standing>(Cancellation))!;
    }

    private FileInfo PartFile(string id) => new(Path.Combine(App.NotesDir, "_", "temp", "user", Users.Alice.Sub!, id + ".part"));

    /// <summary>What another operation holds while it works in the directory.</summary>
    private Task<IDisposable> HoldLockAsync()
        => Task.Run(() => App.Services.GetRequiredService<EntryLocks>().EnterAsync(App.NotesDir), Cancellation);

    private void AnswerAtOnce() => ((UploadService)App.Services.GetRequiredService<IUploadService>()).AnswersAfter = TimeSpan.FromMilliseconds(100);

    private static async Task Eventually(Func<bool> condition, string what)
    {
        DateTime end = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > end)
                Assert.Fail("Timed out waiting until " + what);
            await Task.Delay(20, Cancellation);
        }
    }

    [Fact]
    public async Task The_server_says_how_far_an_upload_got()
    {
        string id = await StartAsync();
        Assert.Equal(new Standing(0, false), await StandingOf(await AskAsync(id)));

        await AssertStatus(HttpStatusCode.OK, await PartAsync(id, "a.bin", 0, false, "abc"));
        Assert.Equal(new Standing(3, false), await StandingOf(await AskAsync(id)));

        // Only to whom it belongs
        await AssertStatus(HttpStatusCode.Gone, await AskAsync(id, Users.Carol));
        await AssertStatus(HttpStatusCode.Gone, await AskAsync(Guid.NewGuid().ToString("N")));
    }

    /// <summary>The answer to the last part got lost: it is sent again.</summary>
    [Fact]
    public async Task The_last_part_sent_again_gets_the_same_answer_and_puts_nothing_twice()
    {
        string id = await StartAsync();
        Assert.Equal("docs/again.bin", await BodyOf(await PartAsync(id, "again.bin", 0, true, "abc")));

        HttpResponseMessage again = await PartAsync(id, "again.bin", 0, true, "abc");

        await AssertStatus(HttpStatusCode.OK, again);
        Assert.Equal("docs/again.bin", await BodyOf(again));
        HttpResponseMessage asked = await AskAsync(id);
        await AssertStatus(HttpStatusCode.OK, asked);
        Assert.Equal("docs/again.bin", await BodyOf(asked));
        Assert.Equal("abc", Tree.Read("docs/again.bin"));
        Assert.False(Tree.Exists("docs/again (1).bin"));
    }

    /// <summary>A request that was cut off on the way, which the server takes for one that is still being sent.</summary>
    [Fact]
    public async Task A_part_sent_again_ends_the_one_that_got_stuck()
    {
        string id = await StartAsync();
        BlockingContent stuck = new(new byte[256 * 1024], new byte[256 * 1024]);
        Task<HttpResponseMessage> first = Client.SendAsync(Users.Alice, HttpMethod.Post, PartUrl(id, "stuck.bin", 0, true, size: 512 * 1024), stuck);
        await Eventually(() => PartFile(id) is { Exists: true, Length: > 0 }, "some of the part is written");

        Standing standing = await StandingOf(await AskAsync(id));
        Assert.InRange(standing.Received, 1, 256 * 1024);
        HttpResponseMessage rest = await Client.PostBytesAsync(Users.Alice, PartUrl(id, "stuck.bin", standing.Received, true, size: 512 * 1024),
            new byte[512 * 1024 - standing.Received]).WaitAsync(Timeout, Cancellation);

        await AssertStatus(HttpStatusCode.OK, rest);
        stuck.Release();
        await AssertStatus(HttpStatusCode.Conflict, await first.WaitAsync(Timeout, Cancellation));
        Assert.Equal(new byte[512 * 1024], File.ReadAllBytes(Tree.Physical("docs/stuck.bin")));
    }

    [Fact]
    public async Task A_file_that_is_not_all_there_is_not_put_in_place()
    {
        string id = await StartAsync();

        Assert.Equal(new Standing(3, false), await StandingOf(await PartAsync(id, "short.bin", 0, true, "abc", size: 6)));
        Assert.False(Tree.Exists("docs/short.bin"));

        await AssertStatus(HttpStatusCode.OK, await PartAsync(id, "short.bin", 3, true, "def", size: 6));
        Assert.Equal("abcdef", Tree.Read("docs/short.bin"));
    }

    /// <summary>What made large uploads fail: putting the file in place took longer than a proxy waits, and the last part was sent again.</summary>
    [Fact]
    public async Task Putting_it_in_place_goes_on_after_the_answer_and_nothing_is_written_any_more()
    {
        AnswerAtOnce();
        string id = await StartAsync();
        await AssertStatus(HttpStatusCode.OK, await PartAsync(id, "large.bin", 0, false, "abc"));
        using (await HoldLockAsync())
        {
            Assert.True((await StandingOf(await PartAsync(id, "large.bin", 3, true, "def", size: 6))).Placing);
            Assert.True((await StandingOf(await PartAsync(id, "large.bin", 3, true, "def", size: 6))).Placing);
            Assert.True((await StandingOf(await PartAsync(id, "large.bin", 0, false, "xyz"))).Placing);
            Assert.True((await StandingOf(await AskAsync(id))).Placing);
            Assert.False(Tree.Exists("docs/large.bin"));
        }

        await Eventually(() => Tree.Exists("docs/large.bin"), "it is put in place");
        await Eventually(() => AskAsync(id).Result.StatusCode == HttpStatusCode.OK, "it is finished");
        Assert.Equal("abcdef", Tree.Read("docs/large.bin"));
        Assert.False(Tree.Exists("docs/large (1).bin"));
    }

    /// <summary>The page that sent it may be closed by then, but it was allowed to put the file there.</summary>
    [Fact]
    public async Task It_is_put_into_a_directory_with_a_password_after_the_request_that_unlocked_it()
    {
        AnswerAtOnce();
        Tree.Config("docs/media", WithPassword("letter"));
        string id = await BodyOf(await WithPasswordAsync(Users.Alice, HttpMethod.Post, "/docs/media?upload=start", "letter"));
        using (await HoldLockAsync())
            Assert.True((await StandingOf(await WithPasswordAsync(Users.Alice, HttpMethod.Post, PartUrl(id, "in.bin", 0, true, "docs/media"),
                "letter", new ByteArrayContent("abc"u8.ToArray())))).Placing);

        await Eventually(() => Tree.Exists("docs/media/in.bin"), "it is put in place");
    }

    private static string WithPassword(string password)
    {
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["passwordHash"] = Notes.Features.Passwords.PasswordHashing.Hash(password, 4);
        return config.ToJsonString();
    }

    [Fact]
    public async Task Why_it_was_refused_is_told_to_who_asks_later()
    {
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(), ("no (1).bin", Cfg.Perms(cdDeny: ["g:team"]))));
        _ = Tree.File("docs/no.bin", "taken");
        string id = await StartAsync();
        await AssertStatus(HttpStatusCode.Forbidden, await PartAsync(id, "no.bin", 0, true, "x"));

        HttpResponseMessage asked = await AskAsync(id);

        await AssertStatus(HttpStatusCode.Forbidden, asked);
        Assert.Contains("no (1).bin", await BodyOf(asked));
        Assert.False(PartFile(id).Exists);
    }

    [Fact]
    public async Task What_fails_on_the_server_can_be_tried_again_with_what_was_sent()
    {
        string id = await StartAsync();
        await AssertStatus(HttpStatusCode.OK, await PartAsync(id, "retry.bin", 0, false, "abc"));
        int left = 1;
        App.BeforeAccessCheck = (_, path) =>
        {
            if (path.EndsWith("retry.bin", StringComparison.Ordinal) && PartFile(id).Length == 6 && Interlocked.Decrement(ref left) == 0)
                throw new IOException("The disk had a problem");
        };

        await AssertStatus(HttpStatusCode.InternalServerError, await PartAsync(id, "retry.bin", 3, true, "def", size: 6));

        Assert.Equal(new Standing(6, false), await StandingOf(await AskAsync(id)));
        await AssertStatus(HttpStatusCode.OK, await PartAsync(id, "retry.bin", 6, true, "", size: 6));
        Assert.Equal("abcdef", Tree.Read("docs/retry.bin"));
    }

    [Fact]
    public async Task One_that_is_aborted_while_it_waits_is_not_put_in_place()
    {
        AnswerAtOnce();
        string id = await StartAsync();
        using (await HoldLockAsync())
        {
            Assert.True((await StandingOf(await PartAsync(id, "aborted.bin", 0, true, "abc"))).Placing);
            await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Alice, $"/docs?upload={id}&abort"));
        }

        await Eventually(() => AskAsync(id).Result.StatusCode == HttpStatusCode.Gone, "it is gone");
        Assert.False(Tree.Exists("docs/aborted.bin"));
        Assert.False(PartFile(id).Exists);
    }

    /// <summary>The unzipped copy of an archived folder goes away when it is zipped, with all that is in its data.</summary>
    [Fact]
    public async Task What_is_uploaded_into_an_archived_folder_outlives_its_zipping()
    {
        _ = Tree.File("docs/media/there.md", "x");
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = new JsonObject { ["enabled"] = true };
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/media?config", config.ToJsonString()));
        string id = await StartAsync("docs/media");
        await AssertStatus(HttpStatusCode.OK, await Client.PostBytesAsync(Users.Alice, PartUrl(id, "in.bin", 0, false, "docs/media"), "abc"u8.ToArray()));
        Assert.True(PartFile(id).Exists);

        Assert.True(await App.Services.GetRequiredService<FolderZipper>().ZipAsync(Tree.Physical("docs/media"), onlyIfIdle: false,
            stopsWhenOpened: false));
        HttpResponseMessage last = await Client.PostBytesAsync(Users.Alice, PartUrl(id, "in.bin", 3, true, "docs/media"), "def"u8.ToArray());

        await AssertStatus(HttpStatusCode.OK, last);
        Assert.Equal("abcdef", await BodyOf(await Client.GetAsync(Users.Alice, "/docs/media/in.bin?download")));
    }
}
