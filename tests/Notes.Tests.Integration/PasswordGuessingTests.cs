using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Notes.Tests.Integration;

/// <summary>No way of sending passwords gets more guesses than the dialog does (5, then one per wait). The clock of the app stands still.</summary>
public sealed class PasswordGuessingTests() : PasswordTest(new NotesAppFactory()), IAsyncDisposable
{
    public async ValueTask DisposeAsync() => await App.DisposeAsync();

    private static string Guesses(int count, string? last = null)
        => string.Join(',', Enumerable.Range(0, count).Select(i => Encoded("wrong" + i)).Concat(last is null ? [] : [Encoded(last)]));

    [Fact]
    public async Task Guesses_sent_at_the_same_time()
    {
        HttpResponseMessage[] answers = await Task.WhenAll(Enumerable.Range(0, 60)
            .Select(i => Client.PostJsonAsync(Users.Alice, "/safe?unlock", new { password = "wrong" + i })));

        Assert.Equal(5, answers.Count(answer => answer.StatusCode == HttpStatusCode.Forbidden));
        Assert.Equal(55, answers.Count(answer => answer.StatusCode == HttpStatusCode.TooManyRequests));
    }

    [Fact]
    public async Task Guesses_together_in_the_header()
    {
        await AssertStatus(HttpStatusCode.TooManyRequests, await WithHeaderAsync(Users.Anonymous, HttpMethod.Get, "/safe", Guesses(10, SafePassword)));
        await AssertStatus(HttpStatusCode.TooManyRequests, await GetWithPasswordAsync(Users.Anonymous, "/safe", SafePassword));

        App.Time.Advance(TimeSpan.FromMinutes(1));
        await AssertStatus(HttpStatusCode.OK, await GetWithPasswordAsync(Users.Anonymous, "/safe", SafePassword));
    }

    [Fact]
    public async Task A_few_passwords_for_several_entries_in_one_header_still_work()
    {
        Tree.Config("safe/deeper", WithPassword(Cfg.Folder(Cfg.Perms(inherit: true)), "inner"));

        string header = $"{Encoded("inner")},{Encoded(SafePassword)}";
        for (int i = 0; i < 8; i++)
            await AssertStatus(HttpStatusCode.OK, await WithHeaderAsync(Users.Alice, HttpMethod.Get, "/safe/deeper/more.md", header));
    }

    [Fact]
    public async Task Guesses_at_an_entry_inside_what_is_downloaded()
    {
        Tree.File("outer/open.md", "open");
        Tree.File("outer/locked/x.md", "locked");
        Tree.Config("outer/locked", WithPassword(Cfg.Folder(Cfg.Perms(inherit: true)), "inner"));

        // The right one comes after more wrong ones than are free, so it isn't tried
        Assert.Equal(["open.md"], await NamesInArchiveAsync(Guesses(8, "inner")));
        // They count for the dialog as well
        await AssertStatus(HttpStatusCode.TooManyRequests, await Client.PostJsonAsync(Users.Alice, "/outer/locked?unlock", new { password = "inner" }));

        App.Time.Advance(TimeSpan.FromMinutes(1));
        Assert.Contains("locked/x.md", await NamesInArchiveAsync(Encoded("inner")));
    }

    private async Task<List<string>> NamesInArchiveAsync(string header)
    {
        HttpResponseMessage made = await WithHeaderAsync(Users.Alice, HttpMethod.Post, "/outer?archive=directory", header,
            JsonContent.Create(new { format = "zip", compression = "store" }));
        await AssertStatus(HttpStatusCode.OK, made);
        string id = JsonNode.Parse(await BodyOf(made))!["id"]!.ToString();
        return [.. (await ZipNamesAsync(await Client.GetAsync(Users.Alice, "/outer?archive=" + id))).Where(name => !name.EndsWith('/'))];
    }

    [Theory]
    [InlineData("/safe%5Cinside.md")]
    [InlineData("/safe%5Cmissing.md")]
    [InlineData("/docs%5Ca.md")]
    [InlineData("/docs/%5Ca.md")]
    public async Task An_address_with_a_backslash_leads_nowhere(string address)
    {
        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, address));
        await AssertStatus(HttpStatusCode.NotFound, await Client.PostJsonAsync(Users.Alice, address + "?unlock", new { password = SafePassword }));
    }

    [Fact]
    public async Task Selecting_does_not_tell_what_is_in_a_locked_directory()
    {
        Assert.Empty((await SelectAsync(Users.Alice, "safe/inside.md", "safe/missing.md", "safe/deeper")).Paths);
        // (An entry with a password of its own is listed with a lock, and may be selected)
        Assert.Equal(["safe"], (await SelectAsync(Users.Alice, "safe")).Paths);
    }
}
