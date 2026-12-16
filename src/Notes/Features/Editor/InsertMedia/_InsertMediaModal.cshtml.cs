using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Auth;
using Notes.Features.Components.Upload;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.Markdown.Titles;
using Notes.Features.Preferences.Options;
using Notes.Features.Preferences.Resolution;

namespace Notes.Features.Editor.InsertMedia;

/// <summary>The dialog that puts a file into a markdown file.</summary>
public class _InsertMediaModal : PageModel
{
    /// <summary>The markdown file the link is written into, whose directory the path of the file is relative to.</summary>
    public required string FileVirtualPath { get; init; }

    /// <summary>Where a file goes unless another path is given, relative to the markdown file; its name is added.</summary>
    public string DefaultFolder { get; init; } = "./assets/";

    /// <summary>The format a pasted image is named by (<c>newFileName</c>), with the image's extension in place of its own.</summary>
    public string NewFileName { get; init; } = OptionSettings.DefaultNewFileName;

    /// <summary>Size of the pieces the file is uploaded in, as for any upload.</summary>
    public int ChunkSize { get; init; } = new _Upload().ChunkSize;
}

/// <summary><c>?fragment=insert-media</c>, of a markdown file the user may change.</summary>
public sealed class InsertMediaDialog(AccessTree tree, EntryOptions options) : IEntryFragment
{
    public string Name => "insert-media";

    public FragmentView? ViewFor(EntryRequest request)
        => File.Exists(request.PhysicalPath) && MarkdownTitles.IsMarkdown(request.PhysicalPath)
            && tree.GetAccess(request.User, request.PhysicalPath).CanWrite
            ? new FragmentView("/Features/Editor/InsertMedia/_InsertMediaModal.cshtml", new _InsertMediaModal
            {
                FileVirtualPath = request.VirtualPath,
                NewFileName = options.For(request.User, request.PhysicalPath, isDirectory: false).NewFileName
            })
            : null;
}
