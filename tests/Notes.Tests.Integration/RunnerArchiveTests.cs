using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Notes.Features.ZippedFolders;

namespace Notes.Tests.Integration;

/// <summary>
/// The runner and archived folders: what is in one is matched while it is unzipped (with the titles of its markdown files), and not while it
/// is zipped, when it can only be gone to. An app of its own, as which folders are unzipped is kept by the app.
/// </summary>
public sealed class RunnerArchiveTests() : IntegrationTest(new NotesAppFactory()), IAsyncDisposable
{
    public async ValueTask DisposeAsync() => await App.DisposeAsync();

    private sealed record RunnerAnswer(string Address);

    private async Task<string?> RunAsync(string query)
    {
        HttpResponseMessage response = await Client.GetAsync(Users.Alice, "/?runner=" + Uri.EscapeDataString(query));
        return response.StatusCode == HttpStatusCode.NotFound ? null : (await response.Content.ReadFromJsonAsync<RunnerAnswer>(Cancellation))!.Address;
    }

    [Fact]
    public async Task What_is_in_an_archived_folder_is_matched_only_while_it_is_unzipped()
    {
        Tree.File("docs/vault/note.md", "# Inside title");
        string config = $$"""
                          {
                              "version": "{{Cfg.Version}}",
                              "perms": { "inherit": true },
                              "gitignore": false,
                              "archive": { "enabled": true, "filetype": "7z", "compressionLevel": 1 },
                              "files": []
                          }
                          """;
        await AssertStatus(HttpStatusCode.OK, await Client.PostAsync(Users.Admin, "/docs/vault?config", config));

        Assert.Equal("/docs/vault/note.md", await RunAsync("docs/vault/inside"));

        ArchivedFolders archives = App.Services.GetRequiredService<ArchivedFolders>();
        Assert.True(await App.Services.GetRequiredService<FolderZipper>().ZipAsync(Tree.Physical("docs/vault")));

        Assert.Null(await RunAsync("docs/vault/inside"));
        Assert.Equal("/docs/vault", await RunAsync("docs/vau"));
        // Asking didn't unzip it
        Assert.True(archives.IsZipped(Tree.Physical("docs/vault")));
    }
}
