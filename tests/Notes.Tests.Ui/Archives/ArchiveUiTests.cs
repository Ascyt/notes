using System.Text.RegularExpressions;
using ICSharpCode.SharpZipLib.Zip;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Notes.Features.Components.Selection;
using SharpCompress.Archives;
using SharpCompress.Archives.SevenZip;

namespace Notes.Tests.Ui.Archives;

/// <summary>
/// Downloading as an archive (_ArchiveModal: the dialog, from the toolbar and the selection card) and what covers the page while something
/// long runs (whileBusy, _BusyOverlay), here and for renaming.
/// </summary>
public sealed class ArchiveUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    private ILocator Modal => Page.Locator("#archive-modal");
    private ILocator Overlay => Page.Locator("#busy-overlay");
    private ILocator StoreOption => Page.Locator("#archive-compression-store");
    private ILocator MinOption => Page.Locator("#archive-compression-min");

    private IReadOnlyList<string> ServerSelection
        => App.Services.GetRequiredService<ISelectionService>().Get(Users.Alice.Sub!).Paths;

    private async Task SelectAsync(string directory, params string[] paths)
    {
        await OpenAsync("/" + directory);
        foreach (string path in paths)
            await Page.Locator($".entry-row[data-path='{path}'] .entry-select").First.CheckAsync();
        await Eventually(() => paths.All(ServerSelection.Contains), "the server has the selection");
        await Expect(Page.Locator("#selection-count")).ToHaveAttributeAsync("data-count", paths.Length.ToString());
    }

    /// <summary>
    /// Clicks what starts the download of an archive and returns its name and bytes. The browser sends a download that a link starts without the
    /// header the tests sign in with (nor can it be routed), where a real session's cookie goes along: so the address the page downloads is
    /// asked for again with it.
    /// </summary>
    private async Task<(string Name, byte[] Bytes)> DownloadArchiveAsync(Func<Task> start)
    {
        IDownload download = await Page.RunAndWaitForDownloadAsync(start);
        Assert.Matches(@"\?archive=[0-9a-f-]{36}$", download.Url);
        IAPIResponse response = await Context.APIRequest.GetAsync(download.Url);
        Assert.True(response.Ok, $"{download.Url}: {response.Status}");
        string disposition = response.Headers["content-disposition"];
        string name = Regex.Match(disposition, @"filename=""?([^"";]+)").Groups[1].Value;
        return (name, await response.BodyAsync());
    }

    /// <summary>Clicks what starts the download of a file and returns the downloaded file's name and bytes.</summary>
    private async Task<(string Name, byte[] Bytes)> DownloadAsync(Func<Task> start)
    {
        IDownload download = await Page.RunAndWaitForDownloadAsync(start);
        string path = await download.PathAsync();
        return (download.SuggestedFilename, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
    }

    private static List<string> SevenZipNames(byte[] bytes)
    {
        using IArchive archive = SevenZipArchive.OpenArchive(new MemoryStream(bytes), new SharpCompress.Readers.ReaderOptions());
        return [.. archive.Entries.Where(entry => !entry.IsDirectory).Select(entry => entry.Key!.Replace('\\', '/'))];
    }

    [Fact]
    public async Task What_is_set_for_the_directories_goes_in_unless_its_box_is_unticked()
    {
        Tree.File("set-ui/a.md", "A");
        Tree.File("set-ui/" + ListDefinitions.FileName, ListDefinitions.Of("\"born\": \"line\""));
        Tree.Perms("set-ui", Cfg.PermsText(Cfg.Perms(rwAllow: ["u:alice"], keywordsAllow: ["u:alice"])));
        Tree.Keywords("set-ui", Cfg.Keywords());
        await OpenAsync("/set-ui");
        await Page.Locator("#download-button").ClickAsync();

        // (The permissions are there, but not for Alice)
        await Expect(Page.Locator("#archive-own-files .own-file-choice")).ToHaveCountAsync(2);
        await Page.Locator("[data-own-file='.keywords.json'] input").UncheckAsync();
        (_, byte[] bytes) = await DownloadArchiveAsync(() => Page.Locator("#archive-confirm").ClickAsync());

        Assert.Equal([ListDefinitions.FileName, "a.md"], SevenZipNames(bytes).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_toolbar_asks_how_and_the_lowest_level_is_the_formats()
    {
        await OpenAsync("/docs");
        await Page.Locator("#download-button").ClickAsync();

        await Expect(Modal).ToBeVisibleAsync();
        await Expect(Page.Locator("#archive-format-7z")).ToBeCheckedAsync();
        await Expect(StoreOption).ToBeDisabledAsync();
        await Expect(MinOption).ToBeEnabledAsync();
        await Page.Locator("#archive-compression").SelectOptionAsync("min");

        // A zip is stored without compression at its lowest level, and the choice goes along
        await Page.Locator("label[for='archive-format-zip']").ClickAsync();

        await Expect(StoreOption).ToBeEnabledAsync();
        await Expect(MinOption).ToBeDisabledAsync();
        await Expect(Page.Locator("#archive-compression")).ToHaveValueAsync("store");

        await Page.Locator("label[for='archive-format-7z']").ClickAsync();
        await Expect(Page.Locator("#archive-compression")).ToHaveValueAsync("min");
    }

    [Fact]
    public async Task An_encrypted_zip_is_downloaded_and_the_choice_but_not_the_password_is_kept()
    {
        await OpenAsync("/docs");
        await Page.Locator("#download-button").ClickAsync();
        await Page.Locator("label[for='archive-format-zip']").ClickAsync();
        await Page.Locator("#archive-compression").SelectOptionAsync("store");
        await Page.Locator("#archive-password").FillAsync("correct horse");

        (string name, byte[] bytes) = await DownloadArchiveAsync(() => Page.Locator("#archive-confirm").ClickAsync());

        Assert.EndsWith(".zip", name);
        using (ZipFile zip = new(new MemoryStream(bytes)) { Password = "correct horse" })
        {
            ZipEntry entry = zip.GetEntry("a.md");
            Assert.Equal(256, entry.AESKeySize);
            Assert.Equal(CompressionMethod.Stored, entry.CompressionMethod);
            using StreamReader reader = new(zip.GetInputStream(entry));
            Assert.Equal("a", await reader.ReadToEndAsync(TestContext.Current.CancellationToken));
        }

        await Expect(Overlay).ToBeHiddenAsync();
        await Page.Locator("#download-button").ClickAsync();
        await Expect(Page.Locator("#archive-format-zip")).ToBeCheckedAsync();
        await Expect(Page.Locator("#archive-compression")).ToHaveValueAsync("store");
        await Expect(Page.Locator("#archive-password")).ToHaveValueAsync("");
    }

    [Fact]
    public async Task An_archive_the_server_no_longer_tells_of_isnt_waited_for()
    {
        // The server says it makes one, and after a restart it doesn't know of it
        string id = Guid.NewGuid().ToString();
        IWebSocketRoute? live = null;
        await Page.RouteWebSocketAsync(new Regex("/_/Live"), socket =>
        {
            _ = socket.ConnectToServer();
            live = socket;
        });
        await Page.RouteAsync("**/docs?archive=directory", route => route.FulfillAsync(new RouteFulfillOptions
        {
            Status = 202, ContentType = "application/json", Body = $$"""{"id":"{{id}}"}"""
        }));
        void Tell(string jobs) => live!.Send($$"""{"type":1,"target":"archives","arguments":[{{jobs}}]}""" + '\u001e');

        await OpenAsync("/docs");
        await Page.WaitForFunctionAsync("() => live.isConnected()");
        await Page.Locator("#download-button").ClickAsync();
        await Page.Locator("#archive-confirm").ClickAsync();
        await Expect(Overlay).ToBeVisibleAsync();
        Tell($$"""[{"id":"{{id}}","done":false,"status":{"phase":"writing","step":1,"steps":1,"fraction":0.5},"leftOutUnreadable":false,"failure":null,"failureStatus":null}]""");
        await Expect(Page.Locator("#busy-overlay-work")).ToBeVisibleAsync();
        Tell("[]");

        await Expect(Overlay).ToBeHiddenAsync();
        await Expect(ToastOf("danger")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Enter_in_the_password_field_downloads()
    {
        await OpenAsync("/docs");
        await Page.Keyboard.PressAsync("Alt+PageDown");
        await Expect(Modal).ToBeVisibleAsync();
        await Page.Locator("#archive-password").FillAsync("pw");

        (string name, byte[] bytes) = await DownloadArchiveAsync(() => Page.Locator("#archive-password").PressAsync("Enter"));

        Assert.EndsWith(".7z", name);
        Assert.NotEmpty(bytes);
    }

    [Fact]
    public async Task One_selected_file_downloads_as_it_is_without_asking()
    {
        await SelectAsync("docs", "docs/a.md");

        (string name, byte[] bytes) = await DownloadAsync(() => Page.Locator("#selection-download").ClickAsync());

        Assert.Equal("a.md", name);
        Assert.Equal("a", System.Text.Encoding.UTF8.GetString(bytes));
        await Expect(Modal).ToBeHiddenAsync();
    }

    [Fact]
    public async Task Several_selected_entries_download_as_an_archive_from_another_directory()
    {
        await SelectAsync("docs", "docs/a.md", "docs/nested");
        await OpenAsync("/team");

        await Page.Locator("#selection-download").ClickAsync();
        await Expect(Modal).ToBeVisibleAsync();
        (string name, byte[] bytes) = await DownloadArchiveAsync(() => Page.Locator("#archive-confirm").ClickAsync());

        Assert.EndsWith(".7z", name);
        Assert.Equal(["a.md", "nested/b.md"], SevenZipNames(bytes).Order(StringComparer.Ordinal));
        Assert.Equal(2, ServerSelection.Count);
    }

    [Fact]
    public async Task While_the_archive_is_made_the_page_is_covered_and_leaving_it_asks_first()
    {
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await Page.RouteAsync(new Regex(@"\?archive=directory"), async route =>
        {
            await answer.Task;
            await route.ContinueAsync();
        });
        await OpenAsync("/docs");
        await Page.Locator("#download-button").ClickAsync();
        await Page.Locator("#archive-confirm").ClickAsync();

        await Expect(Overlay).ToBeVisibleAsync();
        Assert.True(await Page.EvaluateAsync<bool>("window.isBusy()"));

        IDownload download = await Page.RunAndWaitForDownloadAsync(() =>
        {
            answer.SetResult();
            return Task.CompletedTask;
        });
        Assert.Matches(@"\?archive=[0-9a-f-]{36}$", download.Url);
        await Expect(Overlay).ToBeHiddenAsync();
        Assert.False(await Page.EvaluateAsync<bool>("window.isBusy()"));
    }

    [Fact]
    public async Task While_the_archive_is_made_a_bar_shows_how_far_it_got()
    {
        // What the server tells about it says it is 40% done, until the test lets the real messages through (the last one, again, then)
        TaskCompletionSource letThrough = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await Page.RouteWebSocketAsync(new Regex(@"/Live\?"), page =>
        {
            IWebSocketRoute server = page.ConnectToServer();
            string? held = null;
            server.OnMessage(frame =>
            {
                if (frame.Text is not { } text)
                    return;
                if (!letThrough.Task.IsCompleted && text.Contains("\"target\":\"archives\""))
                {
                    held = text;
                    text = SaidHalfDone(text);
                }
                page.Send(text);
            });
            _ = letThrough.Task.ContinueWith(_ =>
            {
                if (held is not null)
                    page.Send(held);
            }, TaskScheduler.Default);
        });
        await OpenAsync("/docs");
        await Page.Locator("#download-button").ClickAsync();
        await Page.Locator("#archive-confirm").ClickAsync();

        ILocator bar = Page.Locator("#busy-overlay-progress");
        await Expect(bar).ToBeVisibleAsync();
        await Expect(bar).ToHaveAttributeAsync("aria-valuenow", "40");
        await Expect(Page.Locator("#busy-overlay-spinner")).ToBeHiddenAsync();
        // ...and in words what it is doing
        await Expect(Page.Locator("#busy-overlay-detail")).ToHaveTextAsync("Step 4 of 4: Writing the archive: 12 of 340 files, 1.2 MiB of 40.0 MiB (40%)");

        IDownload download = await Page.RunAndWaitForDownloadAsync(() =>
        {
            letThrough.SetResult();
            return Task.CompletedTask;
        });
        Assert.Matches(@"\?archive=[0-9a-f-]{36}$", download.Url);
        await Expect(Overlay).ToBeHiddenAsync();
    }

    /// <summary>
    /// The messages of a frame of the live connection (SignalR's JSON, each ended by 0x1E), with every archive in the message "archives" told
    /// as being 40% done.
    /// </summary>
    private const char RecordSeparator = '\u001e';

    private static string SaidHalfDone(string frame)
        => string.Concat(frame.Split(RecordSeparator, StringSplitOptions.RemoveEmptyEntries).Select(message =>
        {
            System.Text.Json.Nodes.JsonNode node = System.Text.Json.Nodes.JsonNode.Parse(message)!;
            if ((string?)node["target"] == "archives")
                foreach (System.Text.Json.Nodes.JsonNode? job in node["arguments"]![0]!.AsArray())
                {
                    job!["done"] = false;
                    job["status"] = System.Text.Json.Nodes.JsonNode.Parse(
                        """{"phase":"writing","step":4,"steps":4,"fraction":0.4,"files":12,"totalFiles":340,"bytes":1258291,"totalBytes":41943040}""");
                }
            return node.ToJsonString() + RecordSeparator;
        }));

    /// <summary>docs/outer-ui with open.md, and locked/ inside it with a password.</summary>
    private void OuterWithLockedFolder()
    {
        Tree.File("docs/outer-ui/open.md", "open");
        Tree.File("docs/outer-ui/locked/x.md", "x");
        System.Text.Json.Nodes.JsonObject config = System.Text.Json.Nodes.JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["passwordHash"] = Notes.Features.Passwords.PasswordHashing.Hash("pw", 4);
        Tree.Config("docs/outer-ui/locked", config.ToJsonString());
    }

    [Fact]
    public async Task A_folder_with_a_locked_folder_inside_downloads_without_it()
    {
        OuterWithLockedFolder();
        await OpenAsync("/docs/outer-ui");

        await Page.Locator("#download-button").ClickAsync();
        (_, byte[] bytes) = await DownloadArchiveAsync(() => Page.Locator("#archive-confirm").ClickAsync());

        Assert.Equal(["open.md"], SevenZipNames(bytes));
        await Expect(ToastOf("danger")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task A_folder_with_an_unlocked_folder_inside_downloads_with_it()
    {
        OuterWithLockedFolder();
        await OpenAsync("/docs/outer-ui");
        // Unlocked in this browser, as the dialog does it
        _ = await Page.EvaluateAsync("""
            () => fetch('/docs/outer-ui/locked?unlock', { method: 'POST', body: JSON.stringify({ password: 'pw' }),
                headers: { 'Content-Type': 'application/json',
                           'RequestVerificationToken': document.querySelector('input[name="__RequestVerificationToken"]').value } })
            """);

        await Page.Locator("#download-button").ClickAsync();
        (_, byte[] bytes) = await DownloadArchiveAsync(() => Page.Locator("#archive-confirm").ClickAsync());

        Assert.Equal(["locked/x.md", "open.md"], SevenZipNames(bytes).Order(StringComparer.Ordinal));
        await Expect(ToastOf("danger")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task A_selected_unlocked_folder_downloads_with_what_is_in_it()
    {
        OuterWithLockedFolder();
        await OpenAsync("/docs/outer-ui");
        _ = await Page.EvaluateAsync("""
            () => fetch('/docs/outer-ui/locked?unlock', { method: 'POST', body: JSON.stringify({ password: 'pw' }),
                headers: { 'Content-Type': 'application/json',
                           'RequestVerificationToken': document.querySelector('input[name="__RequestVerificationToken"]').value } })
            """);
        await SelectAsync("docs/outer-ui", "docs/outer-ui/locked", "docs/outer-ui/open.md");

        await Page.Locator("#selection-download").ClickAsync();
        (_, byte[] bytes) = await DownloadArchiveAsync(() => Page.Locator("#archive-confirm").ClickAsync());

        Assert.Equal(["locked/x.md", "open.md"], SevenZipNames(bytes).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_refusal_of_the_server_is_shown_and_the_page_is_usable_again()
    {
        await Page.RouteAsync(new Regex(@"\?archive=directory"), route => route.FulfillAsync(new() { Status = 409, Body = "refused" }));
        await OpenAsync("/docs");
        await Page.Locator("#download-button").ClickAsync();
        await Page.Locator("#archive-confirm").ClickAsync();

        await Expect(ToastOf("danger")).ToBeVisibleAsync();
        await Expect(Overlay).ToBeHiddenAsync();
        await Expect(Modal).ToBeHiddenAsync();
    }

    [Fact]
    public async Task While_an_entry_is_renamed_the_page_is_covered_and_leaving_it_asks_first()
    {
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await Page.RouteAsync(new Regex(@"\?rename="), async route =>
        {
            await answer.Task;
            await route.ContinueAsync();
        });
        await OpenAsync("/docs");
        await Page.Locator("#rename-input").FillAsync("renamed");
        await Page.Locator("#rename-input").PressAsync("Enter");

        await Expect(Overlay).ToBeVisibleAsync();
        Assert.True(await Page.EvaluateAsync<bool>("window.isBusy()"));
        // Shortcuts do nothing meanwhile (Home would go to the root)
        await Page.Keyboard.PressAsync("Home");
        Assert.EndsWith("/docs", new Uri(Page.Url).AbsolutePath);

        answer.SetResult();
        await Page.WaitForURLAsync(new Regex("/renamed$"));
        Assert.True(Tree.IsDirectory("renamed"));
    }
}
