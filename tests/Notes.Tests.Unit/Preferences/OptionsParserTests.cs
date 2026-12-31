using System.Text.Json;
using System.Text.Json.Nodes;
using Notes.Features.Preferences.Options;

namespace Notes.Tests.Unit.Preferences;

/// <summary>What a block of options may say (docs/preferences/options.md, Values), as <see cref="OptionsParser"/> checks it.</summary>
public sealed class OptionsParserTests
{
    private static (OptionsBlock? Block, List<string> Errors) Parse(string json, OptionsPlace place = OptionsPlace.Directory, int? maxPathBytes = null)
    {
        List<string> errors = [];
        using JsonDocument document = JsonDocument.Parse(json);
        return (OptionsParser.Parse(document.RootElement, "options", place, OptionTexts.Default, errors, maxPathBytes), errors);
    }

    private static OptionsBlock Valid(string json, OptionsPlace place = OptionsPlace.Directory)
    {
        (OptionsBlock? block, List<string> errors) = Parse(json, place);
        Assert.True(block is not null, string.Join("\n", errors));
        return block!;
    }

    private static void Invalid(string json, OptionsPlace place = OptionsPlace.Directory)
    {
        (OptionsBlock? block, List<string> errors) = Parse(json, place);
        Assert.Null(block);
        Assert.NotEmpty(errors);
        Assert.All(errors, error => Assert.StartsWith("options", error));
    }

    [Fact]
    public void An_empty_block_inherits_and_sets_nothing()
    {
        OptionsBlock block = Valid("{}");

        Assert.True(block.IsEmpty);
    }

    [Fact]
    public void Every_option_with_a_value_it_takes_is_read()
    {
        OptionsBlock block = Valid("""
            {
              "inherit": false, "title": "Photos", "pinned": true, "lock": "readonly",
              "newFileName": "{dd}.{MM}.{yyyy}.md", "newDirectoryName": "{{x}} {yy}",
              "ordering": { "by": "modified", "direction": "asc" }, "recentlyOpened": 0, "downloadArchive": { "filetype": "zip", "compressionLevel": 0 },
              "autoSave": false, "openMarkdownIn": "editor", "showInCard": false, "editor": "simple", "zoom": 150, "theme": "dark",
              "redirects": { "cats": "/catPictures", "video": { "to": "https://example.com/v?x=1", "listed": true } }
            }
            """);

        Assert.False(block.Inherit);
        Assert.Equal("readonly", block.Settings[OptionSettings.Lock]!.GetValue<string>());
        Assert.Equal("asc", block.Settings[OptionSettings.OrderingDirection]!.GetValue<string>());
        Assert.Equal(0, block.Settings[OptionSettings.RecentlyOpened]!.GetValue<int>());
        Assert.Equal(150, block.Settings[OptionSettings.Zoom]!.GetValue<int>());
        Assert.Equal(new Redirect("/catPictures"), block.Redirects["CATS"]);
        Assert.Equal(new Redirect("https://example.com/v?x=1", Listed: true), block.Redirects["video"]);
    }

    [Fact]
    public void Null_sets_an_option_to_automatic_and_an_object_option_property_by_property()
    {
        OptionsBlock block = Valid("""{ "lock": null, "ordering": null, "downloadArchive": { "filetype": null } }""");

        Assert.True(block.TryGet(OptionSettings.Lock, out JsonNode? value) && value is null);
        Assert.True(block.TryGet(OptionSettings.OrderingBy, out _));
        Assert.True(block.TryGet(OptionSettings.OrderingDirection, out _));
        Assert.True(block.TryGet(OptionSettings.DownloadArchiveFiletype, out _));
        Assert.False(block.TryGet(OptionSettings.DownloadArchiveCompressionLevel, out _));
    }

    [Theory]
    [InlineData("""{ "unknown": 1 }""")]
    [InlineData("""{ "Lock": "readonly" }""")]
    [InlineData("""{ "lock": "frozen" }""")]
    [InlineData("""{ "lock": "readonly", "lock": "locked" }""")]
    [InlineData("""{ "inherit": null }""")]
    [InlineData("""{ "pinned": "yes" }""")]
    [InlineData("""{ "zoom": 155 }""")]
    [InlineData("""{ "zoom": 40 }""")]
    [InlineData("""{ "zoom": 100.5 }""")]
    [InlineData("""{ "downloadArchive": { "compressionLevel": 4 } }""")]
    [InlineData("""{ "ordering": { "by": "name", "sideways": true } }""")]
    [InlineData("""{ "ordering": "name" }""")]
    [InlineData("""{ "ordering": { "by": "field:" } }""")]
    [InlineData("""{ "ordering": { "by": "field:two words" } }""")]
    [InlineData("""{ "ordering": { "by": "Field:born" } }""")]
    [InlineData("""{ "ordering": { "direction": "field:born" } }""")]
    [InlineData("""{ "title": "" }""")]
    [InlineData("""{ "title": "   " }""")]
    [InlineData("""{ "title": "photo‮gpj.exe" }""")]
    [InlineData("""{ "title": "two\nlines" }""")]
    [InlineData("""{ "newFileName": "{yyyy}/{MM}.md" }""")]
    [InlineData("""{ "newFileName": "{year}.md" }""")]
    [InlineData("""{ "newFileName": "{yyyy.md" }""")]
    [InlineData("""{ "newFileName": "a}.md" }""")]
    [InlineData("""{ "newDirectoryName": "con" }""")]
    [InlineData("""{ "newDirectoryName": "x." }""")]
    public void A_value_an_option_doesnt_take_is_an_error(string json)
        => Invalid(json);

    [Fact]
    public void The_order_may_be_by_a_field()
        => _ = Valid("""{ "ordering": { "by": "field:date-of-birth" } }""");

    [Fact]
    public void A_title_may_be_255_characters_and_not_more()
    {
        _ = Valid($$"""{ "title": "{{new string('a', 255)}}" }""");
        Invalid($$"""{ "title": "{{new string('a', 256)}}" }""");
    }

    [Fact]
    public void Local_preferences_set_only_what_the_page_applies()
    {
        _ = Valid("""{ "inherit": false, "theme": "dark", "editor": "code", "zoom": 90, "autoSave": false, "downloadArchive": { "filetype": "zip" } }""",
            OptionsPlace.Local);

        Invalid("""{ "lock": "readonly" }""", OptionsPlace.Local);
        Invalid("""{ "ordering": { "by": "name" } }""", OptionsPlace.Local);
        Invalid("""{ "ordering": null }""", OptionsPlace.Local);
        Invalid("""{ "redirects": {} }""", OptionsPlace.Local);
    }

    [Fact]
    public void A_file_has_no_redirects()
    {
        _ = Valid("""{ "lock": "hidden", "title": "Plan" }""", OptionsPlace.File);

        Invalid("""{ "redirects": { "a": "/b" } }""", OptionsPlace.File);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/catPictures/2026")]
    [InlineData("longB")]
    [InlineData("../other/x.md")]
    [InlineData("/plan.md?edit")]
    [InlineData("/?preferences")]
    [InlineData("../other?ordering.by=modified&before=2026-01-01T10:00:00Z")]
    [InlineData("https://example.com/manual?lang=en")]
    [InlineData("HTTP://example.com")]
    [InlineData("mailto:someone@example.com")]
    public void A_target_is_a_path_or_an_address_of_another_site(string target)
        => _ = Valid($$"""{ "redirects": { "a": "{{target}}" } }""");

    [Theory]
    [InlineData("")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,x")]
    [InlineData("ftp://example.com")]
    [InlineData("https://exa mple.com")]
    [InlineData("https://")]
    [InlineData("/a/../b")]
    [InlineData("/a//b")]
    [InlineData("?edit")]
    [InlineData("/a/?edit")]
    [InlineData("/a?x= y")]
    [InlineData("/a?edit#part")]
    [InlineData("/a/")]
    [InlineData("a/_/b")]
    [InlineData("/.config.json")]
    [InlineData("//evil.example")]
    public void Anything_else_is_no_target(string target)
        => Invalid($$"""{ "redirects": { "a": "{{target}}" } }""");

    [Fact]
    public void An_address_of_another_site_may_be_2048_characters_and_not_more()
    {
        string start = "https://example.com/";
        _ = Valid($$"""{ "redirects": { "a": "{{start + new string('x', 2048 - start.Length)}}" } }""");
        Invalid($$"""{ "redirects": { "a": "{{start + new string('x', 2049 - start.Length)}}" } }""");
    }

    [Fact]
    public void A_path_longer_than_the_limit_is_refused_where_the_limit_is_given()
    {
        string target = "/" + new string('a', 100);

        Assert.NotNull(Parse($$"""{ "redirects": { "a": "{{target}}" } }""").Block);
        (OptionsBlock? block, List<string> errors) = Parse($$"""{ "redirects": { "a": "{{target}}" } }""", maxPathBytes: 50);
        Assert.Null(block);
        Assert.Single(errors);

        // A query isn't part of the path, and has a limit of its own
        string query = "?" + new string('x', 2047);
        Assert.NotNull(Parse($$"""{ "redirects": { "a": "/b{{query}}" } }""", maxPathBytes: 50).Block);
        Assert.Null(Parse($$"""{ "redirects": { "a": "/b{{query}}x" } }""", maxPathBytes: 50).Block);
    }

    [Theory]
    [InlineData("""{ "redirects": { "a/b": "/x" } }""")]
    [InlineData("""{ "redirects": { "..": "/x" } }""")]
    [InlineData("""{ "redirects": { "Cats": "/x", "cats": "/y" } }""")]
    [InlineData("""{ "redirects": { "a": { "listed": true } } }""")]
    [InlineData("""{ "redirects": { "a": { "to": "/x", "listed": "yes" } } }""")]
    [InlineData("""{ "redirects": { "a": { "to": "/x", "pinned": 1 } } }""")]
    [InlineData("""{ "redirects": { "a": { "to": "/x", "title": 1 } } }""")]
    [InlineData("""{ "redirects": { "a": { "to": "/x", "title": " " } } }""")]
    [InlineData("""{ "redirects": { "a": { "to": "/x", "title": "a\u202Eb" } } }""")]
    [InlineData("""{ "redirects": { "a": { "title": "A" } } }""")]
    [InlineData("""{ "redirects": { "a": 1 } }""")]
    [InlineData("""{ "redirects": [] }""")]
    public void Short_names_are_names_once_each_with_a_target(string json)
        => Invalid(json);

    [Fact]
    public void A_redirect_may_have_a_title_and_be_pinned_also_where_it_isnt_listed()
    {
        OptionsBlock block = Valid("""
            { "redirects": {
                "a": { "to": "/x", "title": "An <x>", "listed": true }, "b": { "to": "/x", "title": "B" },
                "c": { "to": "/x", "title": null }, "d": { "to": "/x", "pinned": true }
            } }
            """);

        Assert.Equal(new Redirect("/x", Listed: true, "An <x>"), block.Redirects["a"]);
        Assert.Equal(new Redirect("/x", Listed: false, "B"), block.Redirects["b"]);
        Assert.Equal(new Redirect("/x"), block.Redirects["c"]);
        Assert.Equal(new Redirect("/x", Pinned: true), block.Redirects["d"]);
    }

    [Fact]
    public void Null_takes_a_short_name_away()
    {
        OptionsBlock block = Valid("""{ "redirects": { "cats": null } }""");

        Assert.True(block.Redirects.ContainsKey("cats"));
        Assert.Null(block.Redirects["cats"]);
    }

    [Fact]
    public void A_block_may_have_1000_redirects_and_not_more()
    {
        string Redirects(int count) => "{ \"redirects\": { " + string.Join(", ", Enumerable.Range(0, count).Select(i => $"\"k{i}\": \"/t\"")) + " } }";

        _ = Valid(Redirects(1000));
        Invalid(Redirects(1001));
    }

    [Theory]
    [InlineData("true", "true")]
    [InlineData("150", "150")]
    [InlineData("readonly", "\"readonly\"")]
    public void A_parameter_is_written_as_in_JSON_without_quotes(string text, string json)
        => Assert.Equal(json, OptionsParser.ValueOfParameter(text)!.ToJsonString());

    [Fact]
    public void Null_as_a_parameter_is_automatic()
        => Assert.Null(OptionsParser.ValueOfParameter("null"));
}
