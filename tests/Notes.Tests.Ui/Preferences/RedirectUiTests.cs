using System.Text.Json.Nodes;
using Microsoft.Playwright;

namespace Notes.Tests.Ui.Preferences;

/// <summary>Redirects in the listing and in the address bar.</summary>
public sealed class RedirectUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    [Fact]
    public async Task Holding_right_control_shows_the_short_name_of_a_redirect_with_a_title()
    {
        JsonObject config = JsonNode.Parse(Tree.ReadConfig("docs") ?? Cfg.Folder())!.AsObject();
        config["options"] = JsonNode.Parse("""
            { "redirects": { "video": { "to": "https://example.com/a,b", "title": "A film, shown", "listed": true } } }
            """);
        Tree.Config("docs", config.ToJsonString());
        await OpenAsync("/docs");
        ILocator link = Page.Locator("#redirects-group a");
        await Expect(link).ToHaveTextAsync("A film, shown");

        await Page.Keyboard.DownAsync("ControlRight");
        await Expect(link).ToHaveTextAsync("video");
        await Page.Keyboard.UpAsync("ControlRight");
        await Expect(link).ToHaveTextAsync("A film, shown");

        // What applies writes it as a configuration does
        await OpenAsync("/docs?preferences");
        _ = await Page.WaitForFunctionAsync("""
            () => window.monaco?.editor.getModels().find(model => model.uri.path === '/applies.json')?.getValue()
                .includes('"video": { "to": "https://example.com/a,b", "title": "A film, shown", "listed": true }')
            """);
    }

    [Fact]
    public async Task A_redirect_to_another_site_whose_address_is_not_ASCII_is_answered()
    {
        // (Only a real server refuses such a header)
        JsonObject config = JsonNode.Parse(Tree.ReadConfig("docs") ?? Cfg.Folder())!.AsObject();
        config["options"] = JsonNode.Parse("""{ "redirects": { "umlaut": "https://ü.example/ü?x=ü&y=%20" } }""");
        Tree.Config("docs", config.ToJsonString());
        await OpenAsync("/docs");

        IAPIResponse answer = await Page.APIRequest.GetAsync(new Uri(new Uri(Page.Url), "/docs/umlaut").ToString(), new() { MaxRedirects = 0 });

        Assert.Equal(302, answer.Status);
        Assert.Equal("https://xn--tda.example/%C3%BC?x=%C3%BC&y=%20", answer.Headers["location"]);
    }

    [Fact]
    public async Task A_redirect_with_a_query_opens_its_target_with_it_and_shows_it_in_the_address_bar()
    {
        JsonObject config = JsonNode.Parse(Tree.ReadConfig("docs") ?? Cfg.Folder())!.AsObject();
        config["options"] = JsonNode.Parse("""{ "redirects": { "plan": "a.md?edit&zoom=150" } }""");
        Tree.Config("docs", config.ToJsonString());

        await OpenAsync("/docs/plan");
        await WaitForEditorAsync();

        Assert.EndsWith("/docs/a.md?edit&zoom=150", Page.Url);
        Assert.Equal(1.5, await Page.EvaluateAsync<double>("() => editorZoom.factor"));
    }

    [Fact]
    public async Task Shift_and_a_click_on_a_redirect_into_the_app_opens_its_target_over_the_page()
    {
        JsonObject config = JsonNode.Parse(Tree.ReadConfig("docs") ?? Cfg.Folder())!.AsObject();
        config["options"] = JsonNode.Parse("""{ "redirects": { "plan": { "to": "/docs/a.md", "listed": true } } }""");
        Tree.Config("docs", config.ToJsonString());
        await OpenAsync("/docs");

        await Page.Locator("#redirects-group a").ClickAsync(new() { Modifiers = [KeyboardModifier.Shift] });

        await Expect(Page.Locator("#peek-address")).ToHaveTextAsync("/docs/a.md");
        await Expect(Page.FrameLocator("#peek-frame").Locator(".markdown-body")).ToBeVisibleAsync();
        Assert.EndsWith("/docs", Page.Url);
    }

    [Fact]
    public async Task Redirects_are_in_line_with_the_entries()
    {
        JsonObject config = JsonNode.Parse(Tree.ReadConfig("docs") ?? Cfg.Folder())!.AsObject();
        config["options"] = JsonNode.Parse("""
            {
              "redirects": {
                "team": { "to": "/team", "title": "The team", "listed": true, "pinned": true },
                "video": { "to": "https://example.com/v", "listed": true }
              }
            }
            """);
        config["files"] = JsonNode.Parse("""[ { "name": "a.md", "options": { "pinned": true } } ]""");
        Tree.Config("docs", config.ToJsonString());
        await OpenAsync("/docs");

        ILocator links = Page.Locator("#pinned-group td a");
        await Expect(links).ToHaveCountAsync(2);
        await Expect(links.Nth(1)).ToHaveTextAsync("The team");
        ILocator icons = Page.Locator("#pinned-group td > i, #redirects-group td > i");
        await Expect(icons).ToHaveCountAsync(3);
        float entry = (await icons.Nth(0).BoundingBoxAsync())!.X;
        Assert.Equal(entry, (await icons.Nth(1).BoundingBoxAsync())!.X, tolerance: 2);
        Assert.Equal(entry, (await icons.Nth(2).BoundingBoxAsync())!.X, tolerance: 2);
    }
}
