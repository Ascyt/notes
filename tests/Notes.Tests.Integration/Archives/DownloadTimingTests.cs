using System.Net;

namespace Notes.Tests.Integration.Archives;

/// <summary>A zip download is made while it is sent, so the entries can change (and time pass) while it runs.</summary>
public sealed class DownloadTimingTests : TimingTest
{
    /// <summary>Holds the zip of alice's download when it asks about <paramref name="path"/>, until the returned release is called.</summary>
    private (Task Reached, Action Release) PauseZipAt(string path)
    {
        string physical = Tree.Physical(path);
        TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ManualResetEventSlim release = new();
        App.BeforeAccessCheck = (user, asked) =>
        {
            if (user.FindFirst("sub")?.Value == Users.Alice.Sub && string.Equals(asked, physical, StringComparison.OrdinalIgnoreCase) && reached.TrySetResult())
                _ = release.Wait(Timeout);
        };
        return (reached.Task, release.Set);
    }

    /// <summary>The answer and the names in the zip; no names if the download broke off.</summary>
    private static async Task<(HttpStatusCode? Status, List<string>? Names)> DownloadAsync(Task<HttpResponseMessage> download)
    {
        HttpResponseMessage? response = null;
        try
        {
            response = await download.WaitAsync(Timeout, Cancellation);
            return (response.StatusCode, await ZipNamesAsync(response));
        }
        catch (Exception e) when (e is not TimeoutException)
        {
            return (response?.StatusCode, null);
        }
    }

    [Fact]
    public async Task Read_taken_away_while_a_zip_is_made_applies_to_what_is_not_in_it_yet()
    {
        _ = Tree.File("docs/z-last.md", "after the pause");
        (Task reached, Action release) = PauseZipAt("docs/nested");
        Task<HttpResponseMessage> download = Client.GetAsync(Users.Alice, "/docs?download");
        await reached.WaitAsync(Timeout, Cancellation);

        Tree.Config("docs", Cfg.Folder(Cfg.Perms(rwDeny: ["g:team"])));
        release();

        (HttpStatusCode? status, List<string>? names) = await DownloadAsync(download);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.NotNull(names);
        Assert.Contains("a.md", names);
        Assert.DoesNotContain("z-last.md", names);
    }

    [Fact]
    public async Task A_file_deleted_while_a_zip_is_made_breaks_off_the_download_or_is_left_out_and_the_app_goes_on()
    {
        // The zip has found b.md and is about to put it in
        (Task reached, Action release) = PauseZipAt("docs/nested/b.md");
        Task<HttpResponseMessage> download = Client.GetAsync(Users.Alice, "/docs?download");
        await reached.WaitAsync(Timeout, Cancellation);

        File.Delete(Tree.Physical("docs/nested/b.md"));
        release();

        (_, List<string>? names) = await DownloadAsync(download);
        if (names is not null)
            Assert.DoesNotContain("nested/b.md", names);
        App.BeforeAccessCheck = null;
        await AssertStatus(HttpStatusCode.OK, await Client.GetAsync(Users.Alice, "/docs"));
    }

    [Fact]
    public async Task Stale_uploads_cleared_while_a_zip_of_the_root_is_made_are_not_part_of_it()
    {
        string id = await StartUploadAsync(Users.Alice, "docs");
        _ = await ChunkAsync(Users.Alice, "docs", id, "half.md", 0, false, "half");
        (Task reached, Action release) = PauseZipAt("docs");
        Task<HttpResponseMessage> download = Client.GetAsync(Users.Alice, "/?download");
        await reached.WaitAsync(Timeout, Cancellation);

        App.Time.Advance(TimeSpan.FromHours(2));
        RunStaleUploadsJob();
        release();

        (HttpStatusCode? status, List<string>? names) = await DownloadAsync(download);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.NotNull(names);
        Assert.DoesNotContain(names, name => name.StartsWith("_", StringComparison.Ordinal) || name.EndsWith(".part", StringComparison.Ordinal));
    }
}
