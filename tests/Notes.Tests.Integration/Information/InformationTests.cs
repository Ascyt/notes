using System.Net;
using System.Text.RegularExpressions;
using ImageMagick;
using Notes.Tests.Integration.History;

namespace Notes.Tests.Integration.Information;

/// <summary>What there is to know about an entry (<c>?fragment=information</c>), and for whom.</summary>
public sealed partial class InformationTests(NotesAppFactory app) : HistoryStateTest(app)
{
    /// <summary>The rows of the dialog, by what they say they are.</summary>
    private async Task<Dictionary<string, string>> ShownAsync(string address, TestUser? user = null)
    {
        HttpResponseMessage response = await Client.GetAsync(user ?? Users.Alice, address + "?fragment=information");
        await AssertStatus(HttpStatusCode.OK, response);
        return Row().Matches(await BodyOf(response))
            .ToDictionary(row => row.Groups[1].Value, row => WebUtility.HtmlDecode(row.Groups[2].Value));
    }

    private static byte[] Image(uint width, uint height, MagickFormat format, int orientation = 1)
    {
        using MagickImage image = new(MagickColors.Blue, width, height) { Format = format };
        if (orientation != 1)
        {
            ExifProfile exif = new();
            exif.SetValue(ExifTag.Orientation, (ushort)orientation);
            image.SetProfile(exif);
            // (Written into the profile in place of what it says)
            image.Orientation += orientation;
        }
        return image.ToByteArray();
    }

    [Fact]
    public async Task A_markdown_file_has_its_counts_as_it_is_saved()
    {
        string path = Tree.File("docs/page.md", "# Title\n\n" + string.Concat(Enumerable.Repeat("**wo**rd ", 599)));
        DateTime changed = new(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(path, changed);

        Dictionary<string, string> shown = await ShownAsync("/docs/page.md");

        Assert.Equal("page.md", shown["Name"]);
        Assert.Equal("/docs/page.md", shown["Path"]);
        Assert.Equal("Markdown", shown["Kind"]);
        Assert.Equal("5.3 KiB (5,400 bytes)", shown["Size"]);
        Assert.Equal("3", shown["Lines"]);
        Assert.Equal("600", shown["Words"]);
        Assert.Equal("5,400", shown["Characters"]);
        Assert.Equal("About 3 minutes", shown["Reading time"]);
        Assert.Contains($"datetime=\"{changed:O}\"", shown["Last changed"]);
        Assert.Equal(OperatingSystem.IsWindows(), shown.ContainsKey("Made"));
    }

    [Fact]
    public async Task Other_files_have_what_applies_to_them()
    {
        _ = Tree.File("docs/plain.json", "{}");
        Dictionary<string, string> text = await ShownAsync("/docs/plain.json");
        Assert.Equal("Text (.json)", text["Kind"]);
        Assert.Equal("2 B", text["Size"]);
        Assert.False(text.ContainsKey("Reading time"));

        _ = Tree.File("docs/data.bin", new byte[] { 0, 1, 2 });
        Dictionary<string, string> binary = await ShownAsync("/docs/data.bin");
        Assert.Equal("Other (not text) (.bin)", binary["Kind"]);
        Assert.False(binary.ContainsKey("Lines"));
    }

    [Fact]
    public async Task An_image_has_its_width_and_height_as_it_is_shown()
    {
        _ = Tree.File("docs/wide.png", Image(60, 20, MagickFormat.Png));
        // (Turned by the camera; with the wrong extension; no image at all)
        _ = Tree.File("docs/turned.jpg", Image(60, 20, MagickFormat.Jpeg, orientation: 6));
        _ = Tree.File("docs/really-png.jpg", Image(30, 10, MagickFormat.Png));
        _ = Tree.File("docs/broken.png", "no image");

        Assert.Equal("60 × 20 pixels", (await ShownAsync("/docs/wide.png"))["Width and height"]);
        Assert.Equal("20 × 60 pixels", (await ShownAsync("/docs/turned.jpg"))["Width and height"]);
        Assert.Equal("30 × 10 pixels", (await ShownAsync("/docs/really-png.jpg"))["Width and height"]);
        Dictionary<string, string> broken = await ShownAsync("/docs/broken.png");
        Assert.Equal("Image (.png)", broken["Kind"]);
        Assert.False(broken.ContainsKey("Width and height"));
    }

    [Fact]
    public async Task A_directory_counts_what_the_user_can_open()
    {
        // Of mixed, alice can't open locked.md and closed
        Dictionary<string, string> alice = await ShownAsync("/mixed");
        Assert.Equal(("0", "3"), (alice["Directories in it"], alice["Files in it"]));
        Dictionary<string, string> admin = await ShownAsync("/mixed", Users.Admin);
        Assert.Equal(("1", "4"), (admin["Directories in it"], admin["Files in it"]));

        // Said whether something was left out or not, so that it tells nothing
        foreach (string address in new[] { "/mixed", "/docs" })
            Assert.Contains("Only counts what you can open", await BodyOf(await Client.GetAsync(Users.Alice, address + "?fragment=information")));
    }

    [Fact]
    public async Task What_is_not_listed_is_not_counted_but_for_admins()
    {
        Tree.Config("docs", Cfg.Folder(Cfg.Perms(listedAllow: ["l"]), ("a.md", Cfg.Perms(listedDeny: ["l", "a"]))));

        Assert.Equal("0", (await ShownAsync("/docs"))["Files in it"]);
        Assert.Equal("1", (await ShownAsync("/docs", Users.Admin))["Files in it"]);
    }

    [Fact]
    public async Task The_root_has_no_name_and_no_data_of_the_app()
    {
        Dictionary<string, string> root = await ShownAsync("/");
        Assert.False(root.ContainsKey("Name"));
        Assert.Equal("/", root["Path"]);
        // docs, team, mixed, drop, shelf; readme.md
        Assert.Equal(("5", "1"), (root["Directories in it"], root["Files in it"]));
    }

    [Theory]
    [InlineData("/vault")]
    [InlineData("/vault/secret.md")]
    [InlineData("/mixed/locked.md")]
    [InlineData("/not-there")]
    public async Task What_the_user_cant_open_is_answered_like_its_page(string address)
    {
        HttpStatusCode page = (await Client.GetAsync(Users.Alice, address)).StatusCode;
        Assert.NotEqual(HttpStatusCode.OK, page);
        await AssertStatus(page, await Client.GetAsync(Users.Alice, address + "?fragment=information"));
    }

    [Fact]
    public async Task An_earlier_state_has_none()
    {
        SetRoot(historyAllow: ["g:team"]);
        string then = At(CommitNow());

        await AssertStatus(HttpStatusCode.NotFound, await Client.GetAsync(Users.Alice, "/docs/a.md?fragment=information&" + then));
        foreach (string address in new[] { "/docs/a.md", "/docs" })
        {
            Assert.Contains("id=\"information-button\"", await BodyOf(await Client.GetAsync(Users.Alice, address)));
            Assert.DoesNotContain("id=\"information-button\"", await BodyOf(await Client.GetAsync(Users.Alice, $"{address}?{then}")));
        }
    }

    [GeneratedRegex("<th scope=\"row\">([^<]*)</th><td[^>]*>(.*?)</td>")]
    private static partial Regex Row();
}
