namespace Notes.Features.Components.ChoiceButton;

/// <summary>
/// A button that asks something in a menu, or the same button without the menu where there is nothing to choose. Its script (_ChoiceButton.ts)
/// says which of the two is there, and what it is called.
/// </summary>
public sealed class _ChoiceButton
{
    public const string Script = "Features/Components/ChoiceButton/_ChoiceButton.js";

    /// <summary>The id of the button without the menu; the one with it has "-menu" after it, and what holds both "-group".</summary>
    public required string Id { get; init; }

    public required string Label { get; init; }

    /// <summary>Its icon (Font Awesome classes).</summary>
    public required string Icon { get; init; }

    /// <summary>The look of the button (Bootstrap classes).</summary>
    public string ButtonClass { get; init; } = "btn-outline-secondary";

    /// <summary>Its shortcut, which only the button that is there has.</summary>
    public required string Key { get; init; }

    /// <summary>What the menu has, the first of which Enter takes.</summary>
    public required IReadOnlyList<Choice> Choices { get; init; }
}

/// <param name="Value">What the script is told if it is chosen.</param>
/// <param name="Icon">Font Awesome classes.</param>
public sealed record Choice(string Value, string Label, string Icon);
