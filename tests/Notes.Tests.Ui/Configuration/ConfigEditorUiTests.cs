using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Notes.Features.Operations;
using Notes.Features.ZippedFolders;

namespace Notes.Tests.Ui.Configuration;

/// <summary>The configuration editor (ConfigEditorView.cshtml): of the permissions, for admins; of the configuration, for who is given it.</summary>
public sealed class ConfigEditorUiTests(UiFixture fixture) : UiTest(fixture), IClassFixture<UiFixture>
{
    [Fact]
    public async Task The_permissions_editor_says_what_is_wrong_and_saves_what_is_right()
    {
        IBrowserContext admin = await NewContextAsync(Users.Admin);
        IPage page = await admin.NewPageAsync();
        _ = await page.GotoAsync("/docs?perms");
        _ = await page.WaitForFunctionAsync("() => window.editor && typeof window.editor.getValue === 'function'");

        _ = await page.EvaluateAsync("() => window.editor.setValue('{ \"version\": \"1.0.0\", \"perms\": { \"inherit\": true, \"rwAllow\": [\"a\"] }, \"files\": [] }')");
        await page.Locator("#save-button").ClickAsync();
        await Assertions.Expect(page.Locator("#config-errors")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator(".toast-card[data-kind='danger']")).ToBeVisibleAsync();
        Assert.Null(Tree.ReadPerms("docs"));

        _ = await page.EvaluateAsync("() => window.editor.setValue('{ \"version\": \"1.0.0\", \"perms\": { \"inherit\": false, \"rwAllow\": [\"u:carol\"] }, \"files\": [] }')");
        await page.Locator("#save-button").ClickAsync();
        await Assertions.Expect(page.Locator("#config-errors")).ToBeHiddenAsync();
        await Eventually(() => Tree.ReadPerms("docs")?.Contains("u:carol") == true, "the permissions are saved");
        await ExpectDisabledWithReason(page.Locator("#save-button"));
        // What was saved has the entry for the file, and the editor shows it
        _ = await page.WaitForFunctionAsync("() => window.editor.getValue().includes('a.md')");

        await page.Locator("#reset-button").ClickAsync();
        Assert.Contains("\"inherit\": true", await page.EvaluateAsync<string>("() => window.editor.getValue()"));
        Assert.Contains("u:carol", Tree.ReadPerms("docs"));
        await admin.DisposeAsync();
    }

    [Fact]
    public async Task The_configuration_is_edited_or_only_shown_as_the_permissions_say()
    {
        Tree.File("docs/hidden.md", "x");
        Tree.Perms("docs", Cfg.PermsText(Cfg.Perms(configAllow: ["u:alice"], configReadonly: ["a"]), ("hidden.md", Cfg.Perms(rwDeny: ["l", "a"]))));
        IBrowserContext admin = await NewContextAsync(Users.Admin);
        IPage page = await admin.NewPageAsync();
        _ = await page.GotoAsync("/docs");
        // The permissions are left of the configuration, and Shift+C opens them
        Assert.Equal(["perms-button", "config-button"], await page.EvaluateAsync<string[]>(
            "() => [...document.querySelectorAll('#perms-button, #config-button')].map(button => button.id)"));
        await page.Keyboard.PressAsync("Shift+C");
        await page.WaitForURLAsync("**/docs?perms");
        await admin.DisposeAsync();

        IBrowserContext alice = await NewContextAsync(Users.Alice);
        page = await alice.NewPageAsync();
        _ = await page.GotoAsync("/docs?config");
        _ = await page.WaitForFunctionAsync("() => window.editor && typeof window.editor.getValue === 'function'");
        Assert.DoesNotContain("hidden.md", await page.EvaluateAsync<string>("() => window.editor.getValue()"));
        _ = await page.EvaluateAsync("() => window.editor.setValue(window.editor.getValue().replace('\"gitignore\": false', '\"gitignore\": true'))");
        await page.Locator("#save-button").ClickAsync();
        await Eventually(() => Tree.ReadConfig("docs")?.Contains("\"gitignore\": true") == true, "the configuration is saved");
        await ExpectDisabledWithReason(page.Locator("#save-button"));
        await alice.DisposeAsync();

        IBrowserContext bob = await NewContextAsync(Users.Bob);
        page = await bob.NewPageAsync();
        List<string> scriptErrors = [];
        page.PageError += (_, error) => scriptErrors.Add(error);
        _ = await page.GotoAsync("/docs?config");
        _ = await page.WaitForFunctionAsync("() => window.editor && typeof window.editor.getValue === 'function'");
        Assert.True(await page.EvaluateAsync<bool>("() => window.editor.getOption(monaco.editor.EditorOption.readOnly)"));
        await Assertions.Expect(page.Locator("#save-button, #reset-button")).ToHaveCountAsync(0);
        Assert.Empty(scriptErrors);
        await bob.DisposeAsync();
    }

    [Fact]
    public async Task Turning_archiving_off_that_takes_long_is_shown_as_saved_and_goes_on()
    {
        // (Nothing else in this class turns archiving off)
        App.Services.GetRequiredService<OngoingWork>().AnswersAfter = TimeSpan.Zero;
        Tree.File("docs/off-ui/note.md", "inside");
        JsonObject config = JsonNode.Parse(Cfg.Folder())!.AsObject();
        config["archive"] = new JsonObject { ["enabled"] = true };
        Tree.Config("docs/off-ui", config.ToJsonString());
        string folder = Tree.Physical("docs/off-ui");
        await App.Services.GetRequiredService<ArchivingSwitch>().ConvertAsync(folder);
        Assert.True(await App.Services.GetRequiredService<FolderZipper>().ZipAsync(folder));
        using ManualResetEventSlim release = new();
        FolderArchiver archiver = App.Services.GetRequiredService<FolderArchiver>();
        archiver.StepReached = step =>
        {
            if (step == ArchiveStep.Unzipping)
                _ = release.Wait(TimeSpan.FromSeconds(60));
        };
        IBrowserContext admin = await NewContextAsync(Users.Admin);
        IPage page = await admin.NewPageAsync();
        try
        {
            _ = await page.GotoAsync("/docs/off-ui?config");
            _ = await page.WaitForFunctionAsync("() => window.editor && typeof window.editor.getValue === 'function'");
            _ = await page.EvaluateAsync("() => window.editor.setValue(window.editor.getValue().replace(/\"enabled\":\\s*true/, '\"enabled\": false'))");
            await page.Locator("#save-button").ClickAsync();

            await ExpectDisabledWithReason(page.Locator("#save-button"));
            await Assertions.Expect(page.Locator("#busy-overlay")).ToBeHiddenAsync();
            await Assertions.Expect(page.Locator("#config-errors")).ToBeHiddenAsync();
            Assert.True(File.Exists(Path.Combine(folder, "_.7z")));
        }
        finally
        {
            release.Set();
            archiver.StepReached = null;
        }
        await Eventually(() => Tree.Exists("docs/off-ui/note.md"), "its archive is unzipped");
        await admin.DisposeAsync();
    }

    [Fact]
    public async Task The_permissions_editor_zooms_like_the_editor_of_a_file()
    {
        const string MonacoFontSize = "() => window.editor.getOption(monaco.editor.EditorOption.fontSize)";
        IBrowserContext admin = await NewContextAsync(Users.Admin);
        IPage page = await admin.NewPageAsync();
        _ = await page.GotoAsync("/docs?config");
        _ = await page.WaitForFunctionAsync("() => window.editor && typeof window.editor.getValue === 'function'");
        double usualSize = await page.EvaluateAsync<double>(MonacoFontSize);

        await page.Locator("#zoom-out-button").ClickAsync();
        Assert.True(await page.EvaluateAsync<double>(MonacoFontSize) < usualSize);

        // The same zoom in the editor of a file
        _ = await page.GotoAsync("/docs/a.md?edit");
        _ = await page.WaitForFunctionAsync("() => window.editor && typeof window.editor.getValue === 'function'");
        Assert.True(await page.EvaluateAsync<double>(MonacoFontSize) < usualSize);
        await admin.DisposeAsync();
    }
}
