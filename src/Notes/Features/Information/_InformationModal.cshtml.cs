using Notes.Features.EntryActions;
using Notes.Features.Fragments;
using Notes.Features.ImageConversion;
using Notes.Features.Media;

namespace Notes.Features.Information;

/// <summary>What there is to know about an entry. What isn't known (or doesn't apply) is null, and left out.</summary>
public sealed record _InformationModal
{
    /// <summary>Opens the dialog, from the button of the toolbar.</summary>
    public const string Script = "Features/Information/information.js";

    public bool IsDirectory { get; init; }

    /// <summary>Null for the root, which has none.</summary>
    public string? Name { get; init; }
    public required string Path { get; init; }
    public DateTime LastChange { get; init; }
    public DateTime? Created { get; init; }

    // Of a file
    public MediaKind Media { get; init; }
    public bool IsMarkdown { get; init; }
    public bool IsText { get; init; }
    public string Extension { get; init; } = "";
    public long Size { get; init; }
    public TextCounts? Text { get; init; }
    public int? ReadingMinutes { get; init; }
    public ImageDimensions? Dimensions { get; init; }

    // Of a directory: what is directly in it, as far as the user can open and find it
    public int Directories { get; init; }
    public int Files { get; init; }
}

/// <summary><c>?fragment=information</c>, of an entry the user may open.</summary>
public sealed class InformationDialog(EntryInformationReader reader) : IEntryFragment
{
    public string Name => "information";

    // (That the user may open the entry was asked by the FragmentHandler)
    public async Task<FragmentView?> ViewForAsync(EntryRequest request)
        => await reader.ReadAsync(request) is { } information
            ? new FragmentView("/Features/Information/_InformationModal.cshtml", information)
            : null;
}
