using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Components.Upload;
using Notes.Features.Helpers;

namespace Notes.Tests.Integration;

/// <summary>
/// What happens when time runs out while something is going on: the job that clears abandoned uploads, the lifetime of selections, and the
/// notes changing under a running download. The app's clock is moved by the test (no waiting), and operations are held half way where needed.
/// Each test has an app of its own, as the clock only moves forward. Skip them with <c>--filter-not-trait "Category=Timing"</c>.
/// </summary>
[Trait("Category", "Timing")]
public abstract class TimingTest() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    public async ValueTask DisposeAsync()
    {
        App.BeforeAccessCheck = null;
        await App.DisposeAsync();
    }

    protected static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Holds the lock of every entry, as an operation on all of them would. (In a flow of its own: what a flow holds counts for whatever it
    /// starts, and the requests of the test server may run in the test's flow.)
    /// </summary>
    protected Task<IDisposable> HoldLockOfAllEntriesAsync()
        => Task.Run(() => App.Services.GetRequiredService<EntryLocks>().EnterAsync(App.NotesDir), Cancellation);

    protected void RunStaleUploadsJob()
    {
        using IServiceScope scope = App.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ClearStaleUploadsJob>().Run();
    }

    protected string UploadTempDirectory(TestUser user) => Path.Combine(App.NotesDir, "_", "temp", "user", user.Sub!);

    protected static async Task Eventually(Func<bool> condition, string what)
    {
        DateTime end = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > end)
                Assert.Fail("Timed out waiting until " + what);
            await Task.Delay(20, Cancellation);
        }
    }

    protected async Task<string> StartUploadAsync(TestUser user, string directory)
    {
        HttpResponseMessage response = await Client.PostAsync(user, "/" + directory + "?upload=start");
        await AssertStatus(HttpStatusCode.OK, response);
        return await BodyOf(response);
    }

    protected Task<HttpResponseMessage> ChunkAsync(TestUser user, string directory, string id, string name, long offset, bool last, HttpContent content)
        => Client.SendAsync(user, HttpMethod.Post, $"/{directory}?upload={id}&name={Uri.EscapeDataString(name)}&offset={offset}" + (last ? "&last" : ""), content);

    protected Task<HttpResponseMessage> ChunkAsync(TestUser user, string directory, string id, string name, long offset, bool last, string contents)
        => ChunkAsync(user, directory, id, name, offset, last, new ByteArrayContent(Encoding.UTF8.GetBytes(contents)));
}
