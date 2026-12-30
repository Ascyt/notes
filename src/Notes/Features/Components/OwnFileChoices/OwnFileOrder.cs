using Notes.Features.OwnFiles;

namespace Notes.Features.Components.OwnFileChoices;

/// <summary>The order of the boxes in the dialogs: what is harmless first, what decides who may do what last.</summary>
public static class OwnFileOrder
{
    public static IReadOnlyList<OwnFile> All { get; } = [.. OwnFile.All.OrderBy(Of)];

    public static int Of(OwnFile file)
        => file == OwnFile.Keywords ? 0 : file == OwnFile.ListDefinition ? 1 : file == OwnFile.Configuration ? 2 : 3;
}
