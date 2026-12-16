using Notes.Features.Configuration;
using Notes.Features.Configuration.Migrations;

namespace Notes.Tests.Unit.Permissions;

/// <summary>The <c>.perms.json</c> next to the <c>.config.json</c>, as <see cref="FolderConfigStore"/> reads and writes the two.</summary>
public sealed class PermsFileTests : IDisposable
{
    private readonly TempNotes _notes = new();

    public void Dispose() => _notes.Dispose();

    private const string Old = """
        { "version": "2.2.0", "perms": { "inherit": false }, "gitignore": true, "files": [ { "name": "a.md", "perms": { "inherit": false } } ] }
        """;

    private bool Inherits(string directory = "") => _notes.Store.Get(_notes.P(directory)).Perms!.Perms.Inherit;

    [Fact]
    public void An_old_configuration_counts_until_both_files_are_written()
    {
        _notes.Files.Config("", Old);
        _notes.Files.Perms("", Cfg.PermsText(Cfg.Perms(inherit: true)));

        Assert.False(Inherits());
        Assert.Contains("\"inherit\": false", _notes.Store.ReadPermsText(_notes.Root));

        Assert.Equal(1, _notes.Store.MigrateAll());

        Assert.False(Inherits());
        Assert.DoesNotContain("perms", _notes.Files.ReadConfig("")!);
        Assert.Contains("\"inherit\": false", _notes.Files.ReadPerms(""));
        Assert.Equal(["a.md"], ConfigText.FileNames(_notes.Files.ReadPerms("")!));
        Assert.Equal(0, _notes.Store.MigrateAll());
    }

    [Fact]
    public void Saving_either_moves_the_permissions_out_of_an_old_configuration()
    {
        _notes.Files.Config("one", Old);
        _notes.Files.Config("two", Old);

        _notes.Store.WriteText(_notes.P("one"), ConfigText.Default([], ConfigVersions.Current));
        _notes.Store.WritePermsText(_notes.P("two"), Cfg.PermsText(Cfg.Perms(rwAllow: ["u:alice"])));

        Assert.False(Inherits("one"));
        Assert.False(_notes.Store.Get(_notes.P("one")).Config!.Gitignore);
        Assert.Contains("u:alice", _notes.Store.Get(_notes.P("two")).Perms!.Perms.RwAllow);
        Assert.True(_notes.Store.Get(_notes.P("two")).Config!.Gitignore);
        Assert.DoesNotContain("perms", _notes.Files.ReadConfig("two")!);
    }

    [Fact]
    public void Permissions_of_a_folder_without_a_configuration_count()
    {
        _notes.Files.Perms("dir", Cfg.PermsText(Cfg.Perms(inherit: false)));

        Assert.False(Inherits("dir"));
        Assert.Null(_notes.Store.Get(_notes.P("dir")).Config);
        Assert.Null(_notes.Store.ReadText(_notes.P("dir")));
    }

    [Fact]
    public void A_change_of_either_file_is_seen_also_one_that_is_gone()
    {
        _notes.Files.Config("", Cfg.Folder(Cfg.Perms(inherit: false)));
        Assert.False(Inherits());

        _notes.Files.Perms("", Cfg.PermsText(Cfg.Perms(inherit: true)));
        _notes.Store.Rescan();
        Assert.True(Inherits());

        File.Delete(Path.Combine(_notes.Root, ".perms.json"));
        _notes.Store.Rescan();
        Assert.Null(_notes.Store.Get(_notes.Root).Perms);
        Assert.NotNull(_notes.Store.Get(_notes.Root).Config);

        File.Delete(Path.Combine(_notes.Root, ".config.json"));
        _notes.Store.Rescan();
        Assert.Null(_notes.Store.Get(_notes.Root).Config);
    }

    [Fact]
    public void Entries_of_both_files_follow_the_files()
    {
        _notes.Files.Config("dir", Cfg.Folder(Cfg.Perms(), ("a.md", Cfg.Perms(inherit: false))));
        string dir = _notes.P("dir");

        _notes.Store.FileAdded(dir, "b.md");
        _notes.Store.FileRenaming(dir, "a.md", "c.md");
        Assert.False(_notes.Store.Get(dir).Perms!.FindFile("c.md")!.Inherit);
        _notes.Store.FileRenamed(dir, "a.md", "c.md");

        Assert.Equal(["b.md", "c.md"], ConfigText.FileNames(_notes.Store.ReadText(dir)!)!.Order());
        Assert.Equal(["b.md", "c.md"], ConfigText.FileNames(_notes.Store.ReadPermsText(dir)!)!.Order());
        Assert.False(_notes.Store.Get(dir).Perms!.FindFile("c.md")!.Inherit);

        _notes.Store.FileRemoved(dir, "c.md");
        Assert.Equal(["b.md"], ConfigText.FileNames(_notes.Store.ReadPermsText(dir)!));
        Assert.Equal(["b.md"], ConfigText.FileNames(_notes.Store.ReadText(dir)!));
    }

    [Fact]
    public void A_renamed_file_keeps_its_permissions_out_of_an_old_configuration()
    {
        _notes.Files.Config("", Old);

        _notes.Store.FileRenaming(_notes.Root, "a.md", "b.md");
        _notes.Store.FileRenamed(_notes.Root, "a.md", "b.md");

        Assert.False(_notes.Store.Get(_notes.Root).Perms!.FindFile("b.md")!.Inherit);
        Assert.Null(_notes.Store.Get(_notes.Root).Perms!.FindFile("a.md"));
    }
}
