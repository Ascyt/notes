using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;
using Notes.Features.Components.Selection;

namespace Notes.Tests.Ui;

/// <summary>
/// The app on a real port (Kestrel), and a real browser. The browser is the Edge (or Chrome) installed on the machine, so Playwright doesn't
/// need to download one; set NOTES_UI_BROWSER to "chrome" or "chromium" to use another. Without any, the tests are skipped.
/// </summary>
public class UiFixture : IAsyncLifetime
{
    public UiFixture()
    {
        App = new NotesAppFactory();
    }

    /// <summary>With an app of the kind given (with other settings).</summary>
    protected UiFixture(NotesAppFactory app)
    {
        App = app;
    }

    /// <param name="clockStart">Where the app's clock starts, instead of the real time.</param>
    protected UiFixture(DateTimeOffset clockStart)
    {
        App = new NotesAppFactory { Time = new FakeTimeProvider(clockStart) };
    }

    public NotesAppFactory App { get; }
    public string BaseUrl { get; private set; } = "";
    public IBrowser? Browser { get; private set; }
    public string? Unavailable { get; private set; }
    private IPlaywright? _playwright;

    public async ValueTask InitializeAsync()
    {
        App.UseKestrel(0);
        App.StartServer();
        BaseUrl = App.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First().Replace("[::]", "localhost").Replace("0.0.0.0", "localhost");

        try
        {
            _playwright = await Playwright.CreateAsync();
            string channel = Environment.GetEnvironmentVariable("NOTES_UI_BROWSER") ?? (OperatingSystem.IsWindows() ? "msedge" : "chrome");
            Browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Channel = channel == "chromium" ? null : channel, Headless = Environment.GetEnvironmentVariable("NOTES_UI_HEADED") is null });
        }
        catch (PlaywrightException e)
        {
            Unavailable = "No browser for the UI tests: " + e.Message.Split('\n')[0];
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Browser is not null)
            await Browser.DisposeAsync();
        _playwright?.Dispose();
        await App.DisposeAsync();
    }
}

/// <summary>An app whose requests don't wait for unzipping (see <see cref="NoWaitForUnzippingNotesAppFactory"/>).</summary>
public sealed class NoWaitForUnzippingFixture() : UiFixture(new NoWaitForUnzippingNotesAppFactory());

/// <summary>A page of the app in the browser, as one of the <see cref="Users"/>, on the <see cref="BaseTree"/> (fresh for every test).</summary>
public abstract class UiTest : IAsyncLifetime
{
    protected UiTest(UiFixture fixture)
    {
        Fixture = fixture;
    }

    protected UiFixture Fixture { get; }
    protected NotesAppFactory App => Fixture.App;
    protected NotesTree Tree => App.Tree;
    protected IBrowserContext Context { get; private set; } = null!;
    protected IPage Page { get; private set; } = null!;

    /// <summary>Who the browser is; change before <see cref="OpenAsync"/>.</summary>
    protected virtual TestUser User => Users.Alice;

    public async ValueTask InitializeAsync()
    {
        if (Fixture.Unavailable is { } reason)
            Assert.Skip(reason);

        App.ResetNotes();
        BaseTree.Create(Tree);
        ISelectionService selections = App.Services.GetRequiredService<ISelectionService>();
        foreach (TestUser user in new[] { Users.Admin, Users.Alice, Users.Bob, Users.Carol })
            selections.EndTransfer(user.Sub!, clear: true);

        Context = await NewContextAsync(User);
        Page = await Context.NewPageAsync();
    }

    // Far more than anything takes by itself: the test classes run at the same time, and an operation that writes much to the disk may take long then
    private const int WaitAtMost = 30_000;

    static UiTest() => Assertions.SetDefaultExpectTimeout(WaitAtMost);

    protected async Task<IBrowserContext> NewContextAsync(TestUser user)
    {
        Dictionary<string, string> headers = [];
        if (user.ToHeader() is { } header)
            headers[TestUser.HeaderName] = header;
        IBrowserContext context = await Fixture.Browser!.NewContextAsync(new BrowserNewContextOptions { BaseURL = Fixture.BaseUrl, ExtraHTTPHeaders = headers });
        context.SetDefaultTimeout(WaitAtMost);
        // What the site's policy blocked (an inline script or handler, a script from elsewhere) is only said in the console, and the test
        // would pass if it doesn't use what didn't run. So every test also checks that nothing was blocked.
        context.Console += (_, message) =>
        {
            if (message.Text.Contains("Content Security Policy", StringComparison.OrdinalIgnoreCase))
                lock (_blockedByPolicy)
                    _blockedByPolicy.Add(message.Text);
        };
        return context;
    }

    /// <summary>
    /// Moves the app's clock on a second at a time until the condition holds, or for at most 10 s: how far work got is told to the pages every
    /// second by that clock (<see cref="Notes.Features.Live.LiveUpdates.ProgressEvery"/>), which doesn't move by itself in the tests.
    /// </summary>
    protected async Task MoveClockUntilAsync(Func<Task<bool>> condition)
    {
        for (DateTime giveUp = DateTime.UtcNow.AddSeconds(10); !await condition() && DateTime.UtcNow <= giveUp; await Task.Delay(100))
            App.Time.Advance(Notes.Features.Live.LiveUpdates.ProgressEvery);
    }

    private readonly List<string> _blockedByPolicy = [];
    private bool _blockingAllowed;

    /// <summary>For a test of an attack, which the policy may stop as well: that it blocked something is no failure then.</summary>
    protected void AllowBlockingByPolicy() => _blockingAllowed = true;

    public async ValueTask DisposeAsync()
    {
        if (Context is not null)
            await Context.DisposeAsync();
        lock (_blockedByPolicy)
            Assert.True(_blockingAllowed || _blockedByPolicy.Count == 0, "The Content Security Policy blocked something:\n" + string.Join("\n", _blockedByPolicy));
    }

    protected async Task OpenAsync(string path)
    {
        IResponse? response = await Page.GotoAsync(path);
        Assert.True(response?.Ok, $"{path}: {response?.Status}");
    }

    /// <summary>The newest message of the toast stack.</summary>
    protected ILocator Toast => Page.Locator(".toast-card").First;

    /// <summary>The newest message of a kind ("success", "info", "warning" or "danger"). Tests check the kind, never the wording.</summary>
    protected ILocator ToastOf(string kind) => Page.Locator($".toast-card[data-kind='{kind}']").First;

    /// <summary>That a control is disabled and says why (whatever the words are).</summary>
    protected static async Task ExpectDisabledWithReason(ILocator control)
        => await Assertions.Expect(control).ToHaveAttributeAsync("data-disabled-reason", new System.Text.RegularExpressions.Regex(@"\S"));

    protected static ILocatorAssertions Expect(ILocator locator) => Assertions.Expect(locator);

    protected static IPageAssertions Expect(IPage page) => Assertions.Expect(page);

    /// <summary>Waits until the file system shows what the page did (it doesn't wait for the server by itself).</summary>
    protected static async Task Eventually(Func<bool> condition, string what)
    {
        DateTime end = DateTime.UtcNow.AddMilliseconds(WaitAtMost);
        while (!Holds(condition))
        {
            if (DateTime.UtcNow > end)
                Assert.Fail("Timed out waiting until " + what);
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>A file that the server is still writing can't be read yet, which only means that the condition doesn't hold yet.</summary>
    private static bool Holds(Func<bool> condition)
    {
        try
        {
            return condition();
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>What is typed into in the simple editor of a file (#simple-editor is the frame around it).</summary>
    protected ILocator SimpleEditor => Page.Locator("#simple-editor .cm-content");

    protected Task<string> SimpleTextAsync() => Page.EvaluateAsync<string>("() => simpleEditor.getText()");

    protected async Task ExpectSimpleTextAsync(string text)
        => await Page.WaitForFunctionAsync("text => simpleEditor.getText() === text", text);

    protected Task SelectInSimpleEditorAsync(int start, int end)
        => Page.EvaluateAsync("([start, end]) => simpleEditor.select(start, end)", new[] { start, end });

    /// <summary>Waits for the Monaco editor of the page.</summary>
    protected async Task WaitForEditorAsync()
        => await Page.WaitForFunctionAsync("() => window.editor && typeof window.editor.getValue === 'function'"); // (window.editor alone is also the element with that id)
}
