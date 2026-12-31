using System.Net;
using System.Net.Http.Headers;
using Notes.Host;

namespace Notes.Tests.Integration.Site;

/// <summary>What answers while the app starts (docs/administration/deployment.md, While the app starts).</summary>
public sealed class StartingPageTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_address_says_that_the_app_starts_until_it_does()
    {
        StartingPage page = await StartingPage.ShowAsync(["--urls", "http://127.0.0.1:0"], "My <notes>");
        using HttpClient client = new() { BaseAddress = new Uri(page.Addresses.First()) };
        page.Show("reading the titles & more");

        using HttpRequestMessage navigation = new(HttpMethod.Get, "/docs/a.md?edit");
        navigation.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
        HttpResponseMessage shown = await client.SendAsync(navigation, Cancellation);
        string html = await shown.Content.ReadAsStringAsync(Cancellation);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, shown.StatusCode);
        Assert.True(shown.Headers.CacheControl?.NoStore);
        Assert.Contains("My &lt;notes&gt; is starting", html);
        Assert.Contains("reading the titles &amp; more", html);

        // What the script of the page asks for
        page.Show("the next step");
        HttpResponseMessage asked = await client.GetAsync("/", Cancellation);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, asked.StatusCode);
        Assert.True(asked.Headers.Contains("X-Starting"));
        Assert.Equal("the next step", await asked.Content.ReadAsStringAsync(Cancellation));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsync("/docs", new StringContent("x"), Cancellation)).StatusCode);

        await page.DisposeAsync();
        _ = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("/", Cancellation));
    }
}
