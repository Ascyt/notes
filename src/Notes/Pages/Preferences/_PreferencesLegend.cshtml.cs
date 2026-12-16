using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Fragments;

namespace Notes.Pages.Preferences;

/// <summary>What the colors of the preferences' right editor mean: the layers an option may come from.</summary>
public class _PreferencesLegend : PageModel
{
    /// <summary>The layers, from the one that comes first.</summary>
    public IReadOnlyList<(string Source, string Label, string Description)> SourcesWith(PreferencesViewTexts texts) =>
    [
        ("forced", texts.SourceForced, texts.LegendForced),
        ("address", texts.SourceAddress, texts.LegendAddress),
        ("local", texts.SourceLocal, texts.LegendLocal),
        ("user", texts.SourceUser, texts.LegendUser),
        ("options", texts.SourceOptions, texts.LegendOptions),
        ("inferred", texts.SourceInferred, texts.LegendInferred),
        ("default", texts.SourceDefault, texts.LegendDefault)
    ];
}

/// <summary><c>?fragment=preferences-legend</c>, for anyone: it is the same everywhere.</summary>
public sealed class PreferencesLegendDialog : IAppFragment
{
    public string Name => "preferences-legend";

    public FragmentView? ViewFor(HttpContext context) => new("/Pages/Preferences/_PreferencesLegend.cshtml", new _PreferencesLegend());
}
