using System.Net;
using System.Text.Json;
using Notes.Features.Operations;
using Notes.Tests.Integration.Operations;

namespace Notes.Tests.Integration.Live;

/// <summary>
/// Who gets a live connection (LiveHub): logged-in users, from the app's own pages or from no page at all. What is sent through it is tested
/// with the feature that sends it (<see cref="StorageOperationsTests"/>, …); closing it once the kill switch is pulled in KillSwitchTests.
/// </summary>
public sealed class LiveConnectionTests(NotesAppFactory app) : IntegrationTest(app)
{
    private static readonly string[] Operations = [OperationsLiveUpdates.MessageName];

    [Fact]
    public async Task Who_isnt_logged_in_gets_the_usual_404()
    {
        HttpRequestException refused = await Assert.ThrowsAsync<HttpRequestException>(()
            => LiveClient.ConnectAsync(App, Users.Anonymous, Operations, Cancellation));
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("http://localhost")]
    [InlineData("https://localhost:8443")]
    public async Task A_page_of_the_app_or_a_program_is_told_what_is_current_once_it_connects(string? origin)
    {
        await using LiveClient page = await LiveClient.ConnectAsync(App, Users.Alice, Operations, Cancellation, origin);
        JsonElement operations = await page.WaitForAsync(OperationsLiveUpdates.MessageName, _ => true, Cancellation);
        Assert.Equal(JsonValueKind.Array, operations.ValueKind);
        Assert.False(page.Closed.IsCompleted);
    }

    [Fact]
    public async Task Where_no_WebSocket_can_be_had_the_page_is_told_over_long_polling()
    {
        await using LiveClient page = await LiveClient.ConnectAsync(App, Users.Alice, Operations, Cancellation, "http://localhost",
            longPolling: true);
        JsonElement operations = await page.WaitForAsync(OperationsLiveUpdates.MessageName, _ => true, Cancellation);
        Assert.Equal(JsonValueKind.Array, operations.ValueKind);
    }

    [Fact]
    public async Task Over_long_polling_too_a_page_of_another_site_is_cut_off()
    {
        try
        {
            await using LiveClient page = await LiveClient.ConnectAsync(App, Users.Alice, Operations, Cancellation, "https://other.example",
                longPolling: true);
            await page.Closed.WaitAsync(TimeSpan.FromSeconds(30), Cancellation);
        }
        catch (Exception e) when (e is not TimeoutException)
        {
            // (Refused while connecting)
        }
    }

    [Fact]
    public async Task A_page_of_another_site_is_cut_off_at_once()
    {
        // (Closed as it opens: either connecting already fails, or the connection closes right after)
        try
        {
            await using LiveClient page = await LiveClient.ConnectAsync(App, Users.Alice, Operations, Cancellation, "https://other.example");
            await page.Closed.WaitAsync(TimeSpan.FromSeconds(30), Cancellation);
        }
        catch (Exception e) when (e is not TimeoutException)
        {
        }
    }
}
