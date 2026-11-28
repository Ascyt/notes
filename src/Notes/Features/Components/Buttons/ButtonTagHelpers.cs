using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Notes.Features.Components.Buttons;

/// <summary>
/// <c>&lt;button-icon icon="fa-solid fa-lock"/&gt;</c>: what a button shows in place of its icon while it works, next to the icon: the icon
/// (<c>.btn-icon</c>) and a hidden spinner (<c>.btn-spinner</c>), which <c>setButtonBusy</c> (site.ts) swaps. Where what the button shows is
/// more than an icon, that is written inside instead (<c>&lt;button-icon&gt;&lt;i …&gt;&lt;/i&gt; Newer&lt;/button-icon&gt;</c>) and is what
/// the spinner takes the place of. No space comes between the two, as buttons are laid out without it.
/// </summary>
[HtmlTargetElement("button-icon")]
public sealed class ButtonIconTagHelper : TagHelper
{
    /// <summary>The classes of the icon (<c>fa-solid fa-lock</c>). Left out where what the spinner replaces is written inside.</summary>
    [HtmlAttributeName("icon")]
    public string? Icon { get; set; }

    /// <summary>A small spinner, for a small button (<c>btn-sm</c>).</summary>
    [HtmlAttributeName("small")]
    public bool IsSmall { get; set; }

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = null;

        if (Icon is not null)
            _ = output.Content.AppendHtml($"<i class=\"{System.Net.WebUtility.HtmlEncode(Icon)} btn-icon\"></i>");
        else
        {
            _ = output.Content.AppendHtml("<span class=\"btn-icon\">");
            _ = output.Content.AppendHtml(await output.GetChildContentAsync());
            _ = output.Content.AppendHtml("</span>");
        }

        string size = IsSmall ? "spinner-border-sm " : "";
        _ = output.Content.AppendHtml($"<span class=\"spinner-border {size}btn-spinner d-none\" aria-hidden=\"true\"></span>");
    }
}

/// <summary>
/// <c>&lt;button action-label="@label" disabled-reason="@reason" icon-only&gt;</c> (also <c>&lt;a&gt;</c>): what a button needs to say what it
/// does, and why it can't be used right now, which site.ts (<c>setButtonDisabled</c>) makes the tooltip and the disabled look from. A
/// button of an icon alone has the label as its <c>aria-label</c> too. No reason (null or empty) is a button that can be used.
/// </summary>
[HtmlTargetElement("button", Attributes = LabelAttribute)]
[HtmlTargetElement("a", Attributes = LabelAttribute)]
public sealed class ActionLabelTagHelper : TagHelper
{
    private const string LabelAttribute = "action-label";

    [HtmlAttributeName(LabelAttribute)]
    public string Label { get; set; } = "";

    [HtmlAttributeName("disabled-reason")]
    public string? DisabledReason { get; set; }

    /// <summary>The button shows no text, so the label is what reads it out.</summary>
    [HtmlAttributeName("icon-only")]
    public bool IsIconOnly { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.Attributes.SetAttribute("data-label", Label);
        if (IsIconOnly)
            output.Attributes.SetAttribute("aria-label", Label);
        // (A string attribute that is null in the view arrives as an empty string)
        bool isDisabled = !string.IsNullOrEmpty(DisabledReason);
        if (isDisabled)
            output.Attributes.SetAttribute("data-disabled-reason", DisabledReason);
        output.Attributes.SetAttribute("aria-disabled", isDisabled ? "true" : "false");
    }
}
