namespace Notes.Features.Runner;

/// <summary>The texts of the runner (<see cref="_Runner"/>), the site's to replace (see docs/development/components.md).</summary>
public class RunnerTexts
{
    /// <summary>The label of the field, as its tooltip and for screen readers.</summary>
    public virtual string Label => "Go to an entry";

    /// <summary>What the empty field shows.</summary>
    public virtual string Placeholder => "Path, or part of each name (docs/us/view, .., /)";

    /// <summary>Shown while the hint key is held, as nothing on the page opens the runner but its shortcut.</summary>
    public virtual string OpenHint => "Space to open runner";

    /// <summary>The query leads nowhere.</summary>
    public virtual string NothingFound => "Nothing found.";

    /// <summary>The server couldn't be asked, or answered with an error.</summary>
    public virtual string Failed => "Could not find out where this leads.";

    /// <summary>The query is longer than any path may be.</summary>
    public virtual string TooLong => "Too long.";
}
