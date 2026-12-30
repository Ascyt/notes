using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Auth;
using Notes.Features.Components.OwnFileChoices;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.OwnFiles;

namespace Notes.Features.Components.Upload;

/// <summary>The dialog of an upload. Which files there are only the browser knows.</summary>
public class _UploadModal : PageModel
{
    /// <summary>The boxes for what archives say about their directories: every kind, hidden until the script found it in one.</summary>
    public required _OwnFileChoices OwnFiles { get; init; }
}

/// <summary><c>?fragment=upload</c>, of a directory the user may add to.</summary>
public sealed class UploadDialog(AccessTree tree, IncomingOwnFiles incomingOwnFiles, OwnFileTexts texts) : IEntryFragment
{
    public string Name => "upload";

    public FragmentView? ViewFor(EntryRequest request)
        => Directory.Exists(request.PhysicalPath) && tree.CreateDeniedReason(request.User, request.PhysicalPath) is null
            ? new FragmentView("/Features/Components/Upload/_UploadModal.cshtml", new _UploadModal { OwnFiles = OwnFilesFor(request) })
            : null;

    // (What decides who may do what is for the user to tick: the archive may be from anywhere)
    private _OwnFileChoices OwnFilesFor(EntryRequest request) => new()
    {
        IdPrefix = "upload", Title = texts.InUpload, IsHidden = true, CssClass = "mb-3",
        Choices = [.. OwnFileOrder.All.Select(file => new OwnFileChoice(file, IsTicked: file == OwnFile.Keywords || !file.IsSettings,
            incomingOwnFiles.WhyNot(request.User, request.PhysicalPath, file), texts.InUploadHintOf(file)))]
    };
}
