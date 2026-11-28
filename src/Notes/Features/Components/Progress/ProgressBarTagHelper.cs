using System.Globalization;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Notes.Features.Components.Progress;

/// <summary>
/// <c>&lt;progress-bar label="@Texts.Progress" percent="0"/&gt;</c>: a Bootstrap progress bar. The script moves it (the width of the bar, and
/// <c>aria-valuenow</c> where there is one). <c>percent</c> is how far it is when the page is made (0 to 100); without it the bar is empty
/// and says no number, which is right for one that only a script fills. Other attributes (<c>id</c>, <c>class</c>, <c>hidden</c>) are those
/// of the frame; the bar inside has <c>bar-id</c> and <c>bar-class</c>.
/// </summary>
[HtmlTargetElement("progress-bar", TagStructure = TagStructure.WithoutEndTag)]
public sealed class ProgressBarTagHelper : TagHelper
{
    /// <summary>What the bar measures, for those who can't see it.</summary>
    [HtmlAttributeName("label")]
    public string Label { get; set; } = "";

    [HtmlAttributeName("percent")]
    public double? Percent { get; set; }

    /// <summary>Striped and moving, so that it shows it is working even while it is at 0.</summary>
    [HtmlAttributeName("striped")]
    public bool IsStriped { get; set; }

    [HtmlAttributeName("bar-id")]
    public string? BarId { get; set; }

    [HtmlAttributeName("bar-class")]
    public string? BarClass { get; set; }

    /// <summary>Made of spans, to be put into text (after a name in a listing) rather than between blocks.</summary>
    [HtmlAttributeName("inline")]
    public bool IsInline { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        string element = IsInline ? "span" : "div";
        output.TagName = element;
        output.TagMode = TagMode.StartTagAndEndTag;
        output.AddClass("progress");
        output.Attributes.SetAttribute("role", "progressbar");
        output.Attributes.SetAttribute("aria-label", Label);

        string? percent = Percent?.ToString("0.##", CultureInfo.InvariantCulture);
        if (percent is not null)
        {
            output.Attributes.SetAttribute("aria-valuemin", "0");
            output.Attributes.SetAttribute("aria-valuemax", "100");
            output.Attributes.SetAttribute("aria-valuenow", percent);
        }

        string classes = "progress-bar" + (IsStriped ? " progress-bar-striped progress-bar-animated" : "") + (string.IsNullOrEmpty(BarClass) ? "" : " " + BarClass);
        string id = BarId is null ? "" : $" id=\"{HtmlEncoder.Default.Encode(BarId)}\"";
        string width = percent is null ? "" : $" style=\"width: {percent}%\"";
        _ = output.Content.AppendHtml($"<{element}{id} class=\"{HtmlEncoder.Default.Encode(classes)}\"{width}></{element}>");
    }
}
