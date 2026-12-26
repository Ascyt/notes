using Microsoft.Playwright;

namespace Notes.Tests.Ui.Uploads;

/// <summary>The upload dialog when requests are cut off (upload-chunks.ts, docs/development/storage-operations.md, Uploads).</summary>
public sealed class InterruptedUploadUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private const int ChunkSize = 8 * 1024 * 1024;

    private static byte[] Contents(int length)
    {
        byte[] contents = new byte[length];
        new Random(1).NextBytes(contents);
        return contents;
    }

    private async Task UploadAsync(string name, byte[] contents)
    {
        await Page.Locator("#upload-input").SetInputFilesAsync([new FilePayload { Name = name, MimeType = "application/octet-stream", Buffer = contents }]);
        await Page.Locator("#upload-confirm").ClickAsync();
    }

    private byte[] Uploaded(string path) => File.ReadAllBytes(Tree.Physical(path));

    /// <summary>What a proxy does that gives up on a request the server carries out all the same.</summary>
    [Fact]
    public async Task An_answer_that_got_lost_is_asked_for_again()
    {
        await OpenAsync("/docs");
        int lost = 0;
        await Page.RouteAsync(url => url.Contains("&last"), async route =>
        {
            _ = await route.FetchAsync();
            lost++;
            await route.FulfillAsync(new() { Status = 524, Body = "A timeout occurred" });
        });

        await UploadAsync("lost-ui.bin", Contents(100));

        await Expect(ToastOf("success")).ToBeVisibleAsync();
        Assert.Equal(1, lost);
        Assert.Equal(Contents(100), Uploaded("docs/lost-ui.bin"));
        Assert.False(Tree.Exists("docs/lost-ui (1).bin"));
    }

    [Fact]
    public async Task A_connection_that_is_lost_for_a_moment_stops_nothing()
    {
        await OpenAsync("/docs");
        int failed = 0;
        await Page.RouteAsync(url => url.Contains("?upload=") && !url.Contains("=start"), async route =>
        {
            // The second part, and the first times it is asked how far the upload got
            if ((route.Request.Url.Contains("offset=" + ChunkSize) || failed > 0) && failed < 3)
            {
                failed++;
                await route.AbortAsync();
                return;
            }
            await route.ContinueAsync();
        });

        await UploadAsync("moment-ui.bin", Contents(ChunkSize + 100));

        await Expect(ToastOf("success")).ToBeVisibleAsync(new() { Timeout = 20000 });
        Assert.Equal(3, failed);
        Assert.Equal(Contents(ChunkSize + 100), Uploaded("docs/moment-ui.bin"));
    }

    /// <summary>As after a restart of the server right when it was finished: how it ended is forgotten, but the file is there.</summary>
    [Fact]
    public async Task One_the_server_doesnt_know_any_more_is_started_over_and_skipped_if_it_is_there()
    {
        await OpenAsync("/docs");
        await Page.RouteAsync(url => url.Contains("&last"), async route =>
        {
            _ = await route.FetchAsync();
            await route.AbortAsync();
        });
        await Page.RouteAsync(url => url.Contains("&state"), route => route.FulfillAsync(new() { Status = 410, Body = "gone" }));

        await UploadAsync("known-ui.bin", Contents(100));

        await Expect(ToastOf("success")).ToBeVisibleAsync();
        Assert.Equal(Contents(100), Uploaded("docs/known-ui.bin"));
        Assert.False(Tree.Exists("docs/known-ui (1).bin"));
    }
}
