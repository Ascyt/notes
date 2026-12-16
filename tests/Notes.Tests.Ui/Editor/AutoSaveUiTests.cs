using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Notes.Features.Live;

namespace Notes.Tests.Ui.Editor;

/// <summary>What the button of auto-save shows, with and without a live connection (live-editing.ts, FileView.ts).</summary>
public sealed partial class AutoSaveUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator AutoSaveButton => Page.Locator("#autosave-button");

    [GeneratedRegex("text-success")]
    private static partial Regex Green();

    [GeneratedRegex("text-warning")]
    private static partial Regex Yellow();

    [GeneratedRegex("text-danger")]
    private static partial Regex Red();

    [Theory]
    [InlineData("code")]
    [InlineData("simple")]
    public async Task It_is_switched_off_and_on_and_saves_what_is_typed(string editor)
    {
        await OpenEditorAsync(editor);
        await Expect(AutoSaveButton).ToHaveClassAsync(Green());

        await AutoSaveButton.ClickAsync();
        await Expect(AutoSaveButton).Not.ToHaveClassAsync(Green());
        await AutoSaveButton.ClickAsync();
        await Expect(AutoSaveButton).ToHaveClassAsync(Green());

        await TypeAsync(editor);
        await MoveClockUntilAsync(() => Task.FromResult(Tree.Read("docs/a.md").Contains("typed ")));
        Assert.Contains("typed ", Tree.Read("docs/a.md"));
    }

    [Fact]
    public async Task Without_a_connection_it_says_so_and_saves_once_there_is_one()
    {
        await Context.RouteAsync("**/_/Live/negotiate**", route => route.AbortAsync());
        await OpenEditorAsync("simple");
        // Connecting, then red when no connection came
        await Expect(AutoSaveButton).ToHaveClassAsync(Yellow());
        await Expect(AutoSaveButton).ToHaveClassAsync(Red(), new LocatorAssertionsToHaveClassOptions { Timeout = 10_000 });
        await TypeAsync("simple");

        await Context.UnrouteAsync("**/_/Live/negotiate**");
        // (The next try may take a while)
        await Expect(AutoSaveButton).ToHaveClassAsync(Green(), new LocatorAssertionsToHaveClassOptions { Timeout = 40_000 });
        await MoveClockUntilAsync(() => Task.FromResult(Tree.Read("docs/a.md").Contains("typed ")));
        Assert.Contains("typed ", Tree.Read("docs/a.md"));
    }

    [Fact]
    public async Task When_the_connection_is_lost_it_isnt_green_though_nothing_is_waiting_to_be_saved()
    {
        await OpenEditorAsync("simple");
        await Expect(AutoSaveButton).ToHaveClassAsync(Green());

        await Context.RouteAsync("**/_/Live/negotiate**", route => route.AbortAsync());
        App.Services.GetRequiredService<LiveConnections>().CloseAll();
        await Expect(AutoSaveButton).ToHaveClassAsync(Yellow());
        await Expect(AutoSaveButton).ToHaveClassAsync(Red(), new LocatorAssertionsToHaveClassOptions { Timeout = 10_000 });

        await Context.UnrouteAsync("**/_/Live/negotiate**");
        await Expect(AutoSaveButton).ToHaveClassAsync(Green(), new LocatorAssertionsToHaveClassOptions { Timeout = 40_000 });
    }

    [Fact]
    public async Task A_change_the_server_doesnt_answer_isnt_shown_as_being_saved()
    {
        // The connection is gone without a word: what the page sends never arrives
        bool isCut = false;
        await Page.RouteWebSocketAsync(new Regex("/_/Live"), socket =>
        {
            IWebSocketRoute server = socket.ConnectToServer();
            socket.OnMessage(message => { if (!isCut) Pass(server, message); });
            server.OnMessage(message => { if (!isCut) Pass(socket, message); });
        });
        await OpenEditorAsync("simple");
        await Expect(AutoSaveButton).ToHaveClassAsync(Green());

        isCut = true;
        await TypeAsync("simple");
        await Expect(AutoSaveButton).ToHaveClassAsync(Yellow(), new LocatorAssertionsToHaveClassOptions { Timeout = 10_000 });
        await Expect(AutoSaveButton).ToHaveClassAsync(Red(), new LocatorAssertionsToHaveClassOptions { Timeout = 10_000 });
    }

    private static void Pass(IWebSocketRoute to, IWebSocketFrame message)
    {
        if (message.Text is { } text)
            to.Send(text);
        else
            to.Send(message.Binary!);
    }

    private async Task OpenEditorAsync(string editor)
    {
        await OpenAsync("/docs/a.md?edit&editor=" + editor);
        if (editor == "code")
            await WaitForEditorAsync();
    }

    private async Task TypeAsync(string editor)
    {
        if (editor == "simple")
            await Page.Locator("#simple-editor").FocusAsync();
        else
            await Page.EvaluateAsync("() => window.editor.focus()");
        await Page.Keyboard.TypeAsync("typed ");
    }
}
