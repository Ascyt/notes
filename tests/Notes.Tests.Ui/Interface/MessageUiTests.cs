using Microsoft.Playwright;

namespace Notes.Tests.Ui.Interface;

/// <summary>The messages a page shows: the toasts (_Toasts.cshtml) and the notice of a forced logout.</summary>
public sealed class MessageUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    [Fact]
    public async Task The_notice_of_a_forced_logout_is_shown_once()
    {
        await Context.AddCookiesAsync([new Cookie { Name = ".notes.notice", Value = "ended", Url = Fixture.BaseUrl }]);

        await OpenAsync("/docs");
        await Expect(Page.Locator("#session-notice")).ToBeVisibleAsync();

        await OpenAsync("/docs");
        await Expect(Page.Locator("#session-notice")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Toasts_go_away_when_clicked()
    {
        await OpenAsync("/docs");
        _ = await Page.EvaluateAsync("() => notify('Hello <b>there</b>', 'info')");

        await Expect(Toast).ToHaveTextAsync("Hello <b>there</b>");
        await Toast.ClickAsync();

        await Expect(Page.Locator(".toast-card")).ToHaveCountAsync(0);
    }
}
