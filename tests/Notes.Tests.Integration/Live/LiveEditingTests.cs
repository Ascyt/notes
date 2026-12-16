using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.Editor;
using Notes.Features.Editor.Live;
using Notes.Features.Helpers;

namespace Notes.Tests.Integration.Live;

/// <summary>
/// Files edited live, with auto-save (LiveDocuments): the changes of several pages merged in the order they came, sent to every page, written a
/// moment later, and what a page that lost its connection gets when it joins again. Each test has an app of its own (its clock is moved).
/// </summary>
public sealed class LiveEditingTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    private const string File = "docs/a.md";
    private readonly List<LiveClient> _pages = [];

    public async ValueTask DisposeAsync()
    {
        foreach (LiveClient page in _pages)
            await page.DisposeAsync();
        await App.DisposeAsync();
    }

    private async Task<LiveClient> PageAsync(TestUser user, Guid? pageId = null)
    {
        LiveClient page = await LiveClient.ConnectAsync(App, user, [LiveDocuments.EditMessage, LiveDocuments.ClosedMessage, LiveDocuments.RejoinMessage, LiveDocuments.CursorMessage], Cancellation,
            entryPath: File, pageId: pageId);
        _pages.Add(page);
        return page;
    }

    private static Task<JsonElement> JoinAsync(LiveClient page, int? since = null)
        => page.InvokeAsync("JoinDocument", [since], Cancellation);

    private static Task<JsonElement> EditAsync(LiveClient page, long seq, int baseVersion, params object[] steps)
        => page.InvokeAsync("EditDocument", [seq, baseVersion, steps], Cancellation);

    /// <summary>Waits until the page got the change that made the version.</summary>
    private static Task<JsonElement> GotAsync(LiveClient page, int version)
        => page.WaitForAsync(LiveDocuments.EditMessage, edit => edit.GetProperty("version").GetInt32() >= version, Cancellation);

    private static bool Ok(JsonElement answer) => answer.GetProperty("ok").GetBoolean();

    /// <summary>Moves the clock past the moment the document is written, until it is.</summary>
    private async Task WaitUntilWrittenAsync(string expected)
    {
        DateTime end = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (ReadOrNull() != expected)
        {
            if (DateTime.UtcNow > end)
                Assert.Fail($"The file was not written: it is '{ReadOrNull()}'");
            App.Time.Advance(LiveDocuments.WriteAfter);
            await Task.Delay(20, Cancellation);
        }
    }

    /// <summary>The file, or null while it is being replaced (which Windows doesn't let it be read during).</summary>
    private string? ReadOrNull()
    {
        try
        {
            return Tree.Read(File);
        }
        catch (IOException)
        {
            return null;
        }
    }

    [Fact]
    public async Task Changes_made_at_the_same_time_are_merged_sent_to_every_page_and_written()
    {
        _ = Tree.File(File, "hello world");
        LiveClient alices = await PageAsync(Users.Alice);
        LiveClient carols = await PageAsync(Users.Carol);
        JsonElement joined = await JoinAsync(alices);
        _ = await JoinAsync(carols);
        Assert.Equal("hello world", joined.GetProperty("text").GetString());

        // Both on version 0: alice inserts at the start, carol replaces "world"
        Assert.True(Ok(await EditAsync(alices, 1, 0, "Oh, ", 11)));
        Assert.True(Ok(await EditAsync(carols, 1, 0, 6, -5, "there")));

        _ = await GotAsync(alices, 2);
        _ = await GotAsync(carols, 2);
        // Carol's change, made on the text without alice's, was moved behind it
        JsonElement second = carols.AllOf(LiveDocuments.EditMessage)[1];
        Assert.Equal("[10,\"there\",-5]", second.GetProperty("ops").GetRawText());
        // Within the one line: no hash, which would go through the whole text
        Assert.Equal(JsonValueKind.Null, second.GetProperty("hash").ValueKind);
        await WaitUntilWrittenAsync("Oh, hello there");
    }

    [Fact]
    public async Task A_change_that_adds_a_line_is_written_right_away_with_the_hash_of_the_text()
    {
        _ = Tree.File(File, "one\ntwo");
        LiveClient page = await PageAsync(Users.Alice);
        _ = await JoinAsync(page);

        Assert.True(Ok(await EditAsync(page, 1, 0, 3, "\nnew", 4)));

        JsonElement edit = await GotAsync(page, 1);
        Assert.Equal(TextHash.Of("one\nnew\ntwo"), edit.GetProperty("hash").GetUInt32());
        // Without the clock being moved
        DateTime end = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (ReadOrNull() != "one\nnew\ntwo" && DateTime.UtcNow < end)
            await Task.Delay(20, Cancellation);
        Assert.Equal("one\nnew\ntwo", ReadOrNull());
    }

    [Fact]
    public async Task A_change_sent_again_is_applied_once()
    {
        _ = Tree.File(File, "abc");
        LiveClient page = await PageAsync(Users.Alice);
        _ = await JoinAsync(page);

        Assert.True(Ok(await EditAsync(page, 1, 0, 3, "d")));
        Assert.True(Ok(await EditAsync(page, 1, 0, 3, "d")));

        _ = await GotAsync(page, 1);
        await WaitUntilWrittenAsync("abcd");
        Assert.Single(page.AllOf(LiveDocuments.EditMessage));
    }

    [Fact]
    public async Task A_page_that_connects_again_gets_what_it_missed_and_its_change_once()
    {
        _ = Tree.File(File, "abc");
        LiveClient first = await PageAsync(Users.Alice);
        LiveClient other = await PageAsync(Users.Carol);
        _ = await JoinAsync(first);
        _ = await JoinAsync(other);
        Assert.True(Ok(await EditAsync(first, 1, 0, "1", 3)));
        _ = await GotAsync(other, 1);
        await first.DisposeAsync();

        // Meanwhile another change, and the page's own change that it didn't learn the fate of is sent again
        Assert.True(Ok(await EditAsync(other, 1, 1, 4, "2")));
        LiveClient again = await PageAsync(Users.Alice, first.PageId);
        JsonElement joined = await JoinAsync(again, since: 0);

        Assert.Equal(1, joined.GetProperty("lastSeq").GetInt64());
        Assert.Equal([1, 2], joined.GetProperty("edits").EnumerateArray().Select(edit => edit.GetProperty("version").GetInt32()));
        Assert.True(Ok(await EditAsync(again, 1, 0, "1", 3)));
        await WaitUntilWrittenAsync("1abc2");
    }

    [Fact]
    public async Task A_save_now_writes_at_once()
    {
        _ = Tree.File(File, "abc");
        LiveClient page = await PageAsync(Users.Alice);
        _ = await JoinAsync(page);
        Assert.True(Ok(await EditAsync(page, 1, 0, 3, "!")));

        JsonElement saved = await page.InvokeAsync("SaveDocumentNow", [], Cancellation);

        Assert.True(Ok(saved));
        Assert.Equal("abc!", Tree.Read(File));
        Assert.Equal(TextHash.Of("abc!"), saved.GetProperty("hash").GetUInt32());
    }

    [Fact]
    public async Task Saving_now_while_changes_are_written_never_leaves_the_file_stuck()
    {
        _ = Tree.File(File, "");
        LiveClient alices = await PageAsync(Users.Alice);
        LiveClient carols = await PageAsync(Users.Carol);
        _ = await JoinAsync(alices);
        _ = await JoinAsync(carols);

        // Each round adds a line (written right away by the timer) while the other page saves now, moves its cursor and the page is loaded
        int version = 0;
        string expected = "";
        for (int round = 0; round < 40; round++)
        {
            LiveClient editing = round % 2 == 0 ? alices : carols;
            LiveClient saving = round % 2 == 0 ? carols : alices;
            object[] steps = expected.Length == 0 ? ["line " + round + "\n"] : [expected.Length, "line " + round + "\n"];
            Task<JsonElement> edit = EditAsync(editing, round / 2 + 1, version, steps);
            Task<JsonElement> save = saving.InvokeAsync("SaveDocumentNow", [], Cancellation);
            // (Answers nothing: only that it ended counts)
            Task cursor = saving.InvokeAsync("MoveCursor", [version, new[] { 0, 0 }], Cancellation).ContinueWith(_ => { }, Cancellation);
            Task<HttpResponseMessage> load = Client.GetAsync(Users.Alice, "/" + File);
            App.Time.Advance(LiveDocuments.WriteAfter);

            await Task.WhenAll(edit, save, cursor, load).WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
            Assert.True(Ok(await edit));
            _ = await load;
            expected += "line " + round + "\n";
            version++;
        }

        JsonElement saved = await alices.InvokeAsync("SaveDocumentNow", [], Cancellation).WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        Assert.True(Ok(saved));
        Assert.Equal(expected, Tree.Read(File));
    }

    /// <summary>
    /// What hung the file for good: its write waited for the lock of the file (an operation on a folder above it ran long), and a save now
    /// came meanwhile. Nothing but the write and the save may wait for that: the page is still loaded, joined and edited.
    /// </summary>
    [Fact]
    public async Task A_file_whose_write_waits_for_its_lock_is_still_loaded_joined_and_edited()
    {
        _ = Tree.File(File, "");
        LiveClient alices = await PageAsync(Users.Alice);
        LiveClient carols = await PageAsync(Users.Carol);
        _ = await JoinAsync(alices);
        _ = await JoinAsync(carols);
        TimeSpan answersWithin = TimeSpan.FromSeconds(10);

        Task<JsonElement> saved;
        // (In a flow of its own, as an operation that runs elsewhere holds it)
        using (await Task.Run(() => App.Services.GetRequiredService<EntryLocks>().EnterAsync(Path.Combine(App.NotesDir, "docs")), Cancellation))
        {
            // A new line is written right away: that write now waits for the lock
            Assert.True(Ok(await EditAsync(alices, 1, 0, "one\n")));
            await Task.Delay(200, Cancellation);
            saved = carols.InvokeAsync("SaveDocumentNow", [], Cancellation);
            await Task.Delay(200, Cancellation);
            Assert.False(saved.IsCompleted);

            Assert.True(Ok(await EditAsync(alices, 2, 1, 4, "two").WaitAsync(answersWithin, Cancellation)));
            HttpResponseMessage load = await Client.GetAsync(Users.Alice, "/" + File).WaitAsync(answersWithin, Cancellation);
            await AssertStatus(HttpStatusCode.OK, load);
            LiveClient anotherTab = await PageAsync(Users.Alice);
            JsonElement joined = await JoinAsync(anotherTab).WaitAsync(answersWithin, Cancellation);
            Assert.Equal("one\ntwo", joined.GetProperty("text").GetString());
            Assert.Equal("", Tree.Read(File));
        }

        // Once the lock is let go of, the write and the save get through, with everything
        Assert.True(Ok(await saved.WaitAsync(answersWithin, Cancellation)));
        Assert.Equal("one\ntwo", Tree.Read(File));
    }

    // ---- Saving by hand, on the version the page had

    private Task<HttpResponseMessage> SaveAsync(TestUser user, string contents, uint? version)
        => Client.SendAsync(user, HttpMethod.Post, "/" + File, new StringContent(contents, System.Text.Encoding.UTF8, "text/plain"),
            headers: version is { } known ? new Dictionary<string, string> { [FileVersions.Header] = known.ToString() } : null);

    [Fact]
    public async Task A_save_on_the_version_the_file_is_at_is_written()
    {
        _ = Tree.File(File, "one\r\ntwo");

        // (The version is of the text with LF, as the page has it)
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "mine", FileVersions.Of("one\ntwo")));

        Assert.Equal("mine", Tree.Read(File));
    }

    [Fact]
    public async Task A_save_on_a_version_the_file_is_no_longer_at_is_refused_and_writes_nothing()
    {
        _ = Tree.File(File, "theirs");

        HttpResponseMessage response = await SaveAsync(Users.Alice, "mine", FileVersions.Of("what the page had"));

        await AssertStatus(HttpStatusCode.PreconditionFailed, response);
        Assert.Equal("theirs", Tree.Read(File));
    }

    [Fact]
    public async Task A_save_that_names_no_version_is_written()
    {
        _ = Tree.File(File, "theirs");

        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Alice, "mine", version: null));

        Assert.Equal("mine", Tree.Read(File));
    }

    [Fact]
    public async Task The_page_of_the_file_has_its_version()
    {
        _ = Tree.File(File, "a\r\nb");

        string page = await BodyOf(await Client.GetAsync(Users.Alice, "/" + File + "?edit"));

        Assert.Contains("\"version\":" + FileVersions.Of("a\nb"), page);
    }

    [Fact]
    public async Task What_is_changed_live_counts_for_a_save_by_hand_before_it_is_written()
    {
        _ = Tree.File(File, "abc");
        LiveClient page = await PageAsync(Users.Alice);
        _ = await JoinAsync(page);
        Assert.True(Ok(await EditAsync(page, 1, 0, 3, "!")));
        _ = await GotAsync(page, 1);

        // Carol's page was loaded before the change: her save would undo it
        await AssertStatus(HttpStatusCode.PreconditionFailed, await SaveAsync(Users.Carol, "carol's", FileVersions.Of("abc")));
        // A page loaded now shows the text as it is live, and saves on its version
        string loaded = await BodyOf(await Client.GetAsync(Users.Carol, "/" + File + "?edit"));
        Assert.Contains("\"version\":" + FileVersions.Of("abc!"), loaded);
        await AssertStatus(HttpStatusCode.OK, await SaveAsync(Users.Carol, "carol's", FileVersions.Of("abc!")));
        await WaitUntilWrittenAsync("carol's");
    }

    [Fact]
    public async Task A_save_of_another_page_is_taken_as_a_change_of_the_document()
    {
        _ = Tree.File(File, "abc");
        LiveClient page = await PageAsync(Users.Alice);
        _ = await JoinAsync(page);

        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Carol, "/" + File, "abcdef"));

        JsonElement edit = await GotAsync(page, 1);
        Assert.Equal("[3,\"def\"]", edit.GetProperty("ops").GetRawText());
        await WaitUntilWrittenAsync("abcdef");
    }

    [Fact]
    public async Task Windows_line_breaks_are_edited_as_LF_and_kept_in_the_file()
    {
        _ = Tree.File(File, "one\r\ntwo\r\n");
        LiveClient page = await PageAsync(Users.Alice);
        JsonElement joined = await JoinAsync(page);
        Assert.Equal("one\ntwo\n", joined.GetProperty("text").GetString());

        Assert.True(Ok(await EditAsync(page, 1, 0, 8, "three\n")));

        await WaitUntilWrittenAsync("one\r\ntwo\r\nthree\r\n");
    }

    // ---- Changes made outside the app

    private string[] Kept()
    {
        string directory = App.Services.GetRequiredService<Notes.Features.Bridges.EntryLocations>()
            .TempDirectoryFor(Tree.Physical(File), LiveDocuments.KeptKind);
        return Directory.Exists(directory) ? Directory.GetFiles(directory) : [];
    }

    [Fact]
    public async Task A_file_changed_outside_the_app_wins_over_changes_not_written_yet_which_are_kept()
    {
        _ = Tree.File(File, "abc");
        LiveClient page = await PageAsync(Users.Alice);
        _ = await JoinAsync(page);
        Assert.True(Ok(await EditAsync(page, 1, 0, 3, "!")));
        _ = await GotAsync(page, 1);

        _ = Tree.File(File, "from outside");
        App.Time.Advance(LiveDocuments.WriteAtLeastEvery);

        _ = await page.WaitForAsync(LiveDocuments.RejoinMessage, _ => true, Cancellation);
        Assert.Equal("from outside", Tree.Read(File));
        string kept = Assert.Single(Kept());
        Assert.Equal("abc!", System.IO.File.ReadAllText(kept));
        // Joined again, the page gets the file as it is now
        JsonElement joined = await JoinAsync(page);
        Assert.Equal("from outside", joined.GetProperty("text").GetString());
    }

    [Fact]
    public async Task A_file_changed_outside_the_app_after_all_was_written_is_shown_as_it_is_now()
    {
        _ = Tree.File(File, "abc");
        LiveClient page = await PageAsync(Users.Alice);
        _ = await JoinAsync(page);
        Assert.True(Ok(await EditAsync(page, 1, 0, 3, "!")));
        await WaitUntilWrittenAsync("abc!");

        _ = Tree.File(File, "from outside");

        string loaded = await BodyOf(await Client.GetAsync(Users.Carol, "/" + File + "?edit"));
        Assert.Contains("from outside", loaded);
        _ = await page.WaitForAsync(LiveDocuments.RejoinMessage, _ => true, Cancellation);
        Assert.Empty(Kept());
    }

    // ---- Who edits it, and where their cursors are

    [Fact]
    public async Task Every_page_of_the_file_is_told_who_edits_it_live()
    {
        _ = Tree.File(File, "abc");
        LiveClient alices = await PageAsync(Users.Alice);
        LiveClient carols = await LiveClient.ConnectAsync(App, Users.Carol, [DocumentEditorsLiveUpdates.MessageName], Cancellation, entryPath: File);
        _pages.Add(carols);

        _ = await JoinAsync(alices);

        JsonElement editors = await carols.WaitForAsync(DocumentEditorsLiveUpdates.MessageName, list => list.GetArrayLength() == 1, Cancellation);
        Assert.Equal(alices.PageId.ToString(), editors[0].GetProperty("page").GetString());
        Assert.Equal("alice", editors[0].GetProperty("name").GetString());
        // Once alice stops, nobody
        _ = await alices.InvokeAsync("LeaveDocument", [], Cancellation);
        _ = await carols.WaitForAsync(DocumentEditorsLiveUpdates.MessageName, list => list.GetArrayLength() == 0, Cancellation);
    }

    [Fact]
    public async Task A_cursor_is_passed_on_moved_behind_the_changes_since_and_given_to_a_page_that_joins_later()
    {
        _ = Tree.File(File, "abc");
        LiveClient alices = await PageAsync(Users.Alice);
        LiveClient carols = await PageAsync(Users.Carol);
        _ = await JoinAsync(alices);
        _ = await JoinAsync(carols);
        Assert.True(Ok(await EditAsync(alices, 1, 0, "xx", 3)));

        // Carol's cursor after "ab", on the text before alice's change
        _ = await carols.InvokeAsync("MoveCursor", [0, new[] { 2, 2 }], Cancellation);

        JsonElement cursor = await alices.WaitForAsync(LiveDocuments.CursorMessage, _ => true, Cancellation);
        Assert.Equal(1, cursor.GetProperty("version").GetInt32());
        Assert.Equal("[4,4]", cursor.GetProperty("cursors").GetRawText());
        Assert.Empty(carols.AllOf(LiveDocuments.CursorMessage));
        LiveClient later = await PageAsync(Users.Alice);
        JsonElement joined = await JoinAsync(later);
        JsonElement known = Assert.Single(joined.GetProperty("cursors").EnumerateArray());
        Assert.Equal(carols.PageId.ToString(), known.GetProperty("page").GetString());
        Assert.Equal("[4,4]", known.GetProperty("cursors").GetRawText());
    }

    [Fact]
    public async Task Who_may_not_change_the_file_can_not_edit_it_live()
    {
        _ = Tree.File(File, "abc");
        LiveClient bobs = await PageAsync(Users.Bob);

        Assert.False(Ok(await JoinAsync(bobs)));
        Assert.False(Ok(await EditAsync(bobs, 1, 0, 3, "x")));
        Assert.Equal("abc", Tree.Read(File));
    }

    [Fact]
    public async Task A_change_that_does_not_fit_the_text_asks_the_page_to_join_again()
    {
        _ = Tree.File(File, "abc");
        LiveClient page = await PageAsync(Users.Alice);
        _ = await JoinAsync(page);

        JsonElement answer = await EditAsync(page, 1, 0, 10, "x");

        Assert.False(Ok(answer));
        Assert.Equal("rejoin", answer.GetProperty("reason").GetString());
    }
}
