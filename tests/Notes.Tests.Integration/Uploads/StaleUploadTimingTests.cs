using System.Net;
using System.Text;
using Notes.Features.Components.Upload;

namespace Notes.Tests.Integration.Uploads;

/// <summary>The hourly job that deletes uploads nobody wrote to for an hour.</summary>
public sealed class StaleUploadTimingTests : TimingTest
{
    [Fact]
    public async Task An_upload_that_was_abandoned_for_more_than_an_hour_is_cleared_and_can_not_be_continued()
    {
        string id = await StartUploadAsync(Users.Alice, "docs");
        await AssertStatus(HttpStatusCode.OK, await ChunkAsync(Users.Alice, "docs", id, "big.md", 0, false, "first part "));

        App.Time.Advance(TimeSpan.FromMinutes(61));
        RunStaleUploadsJob();

        // The page gets a 409, says the upload failed, and offers to upload again
        await AssertStatus(HttpStatusCode.Conflict, await ChunkAsync(Users.Alice, "docs", id, "big.md", 11, true, "second part"));
        Assert.False(Tree.Exists("docs/big.md"));
        Assert.False(Directory.Exists(UploadTempDirectory(Users.Alice)));
    }

    [Fact]
    public async Task An_upload_that_is_slow_but_going_on_is_kept()
    {
        string id = await StartUploadAsync(Users.Alice, "docs");
        _ = await ChunkAsync(Users.Alice, "docs", id, "slow.md", 0, false, "a");

        App.Time.Advance(TimeSpan.FromMinutes(45));
        RunStaleUploadsJob();
        _ = await ChunkAsync(Users.Alice, "docs", id, "slow.md", 1, false, "b");

        App.Time.Advance(TimeSpan.FromMinutes(45));
        RunStaleUploadsJob();
        HttpResponseMessage last = await ChunkAsync(Users.Alice, "docs", id, "slow.md", 2, true, "c");

        await AssertStatus(HttpStatusCode.OK, last);
        Assert.Equal("abc", Tree.Read("docs/slow.md"));
    }

    [Fact]
    public async Task The_job_firing_while_a_chunk_is_being_written_leaves_no_half_file_and_no_server_error()
    {
        string id = await StartUploadAsync(Users.Alice, "docs");
        BlockingContent content = new(Encoding.UTF8.GetBytes(new string('x', 256 * 1024)), Encoding.UTF8.GetBytes("end"));
        Task<HttpResponseMessage> chunk = ChunkAsync(Users.Alice, "docs", id, "racing.md", 0, true, content);
        string temp = Path.Combine(UploadTempDirectory(Users.Alice), id + ".part");
        await Eventually(() => File.Exists(temp) && new FileInfo(temp).Length > 0, "the first part of the chunk is written");

        App.Time.Advance(TimeSpan.FromHours(2));
        RunStaleUploadsJob();
        content.Release();
        HttpResponseMessage response = await chunk.WaitAsync(Timeout, Cancellation);

        // Either the upload made it (the file was in use, so the job left it) or it is refused as gone; never a broken file or a crash
        if (response.StatusCode == HttpStatusCode.OK)
            Assert.Equal(256 * 1024 + 3, new FileInfo(Tree.Physical("docs/racing.md")).Length);
        else
        {
            await AssertStatus(HttpStatusCode.Conflict, response);
            Assert.False(Tree.Exists("docs/racing.md"));
        }
    }

    /// <summary>
    /// The last chunk is written, and the upload waits for the structure lock to put the file in place (another upload, a copy, ... is
    /// running). If the job clears the upload meanwhile, the upload must fail as gone, like any upload the job cleared, not with a server error.
    /// </summary>
    [Fact]
    public async Task The_job_firing_while_a_finished_upload_waits_to_be_put_in_place_is_no_server_error()
    {
        string id = await StartUploadAsync(Users.Alice, "docs");
        string temp = Path.Combine(UploadTempDirectory(Users.Alice), id + ".part");
        Task<HttpResponseMessage> last;
        using (await HoldLockOfAllEntriesAsync())
        {
            last =ChunkAsync(Users.Alice, "docs", id, "waiting.md", 0, true, "all of it");
            await Eventually(() => new FileInfo(temp) is { Exists: true, Length: 9 }, "the last chunk is written");
            await Task.Delay(200, Cancellation); // ...and the upload waits for the lock

            App.Time.Advance(TimeSpan.FromHours(2));
            RunStaleUploadsJob();
            Assert.False(File.Exists(temp));
        }

        HttpResponseMessage response = await last.WaitAsync(Timeout, Cancellation);
        Assert.False(Tree.Exists("docs/waiting.md"));
        await AssertStatus(HttpStatusCode.Conflict, response);
    }

    /// <summary>A request body that sends its first part, then waits until <see cref="Release"/> before sending the rest.</summary>
    private sealed class BlockingContent(byte[] first, byte[] rest) : HttpContent
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _released.TrySetResult();

        protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context)
        {
            await stream.WriteAsync(first);
            await stream.FlushAsync();
            await _released.Task;
            await stream.WriteAsync(rest);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = first.Length + rest.Length;
            return true;
        }
    }
}
