using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Notes.Features.Components.Fields;

/// <summary>
/// <c>&lt;password-field id="…" label="@Texts.Password" show-label="@Texts.ShowPassword" toggle-id="…" max-length="…"/&gt;</c>: a label and a
/// password field with the button that shows what was typed (the script of the dialog it is in turns it on, and sets <c>aria-pressed</c>).
/// What the field needs said or told (a hint, an error) follows it, and is named by <c>described-by</c>.
/// </summary>
[HtmlTargetElement("password-field", TagStructure = TagStructure.WithoutEndTag)]
public sealed class PasswordFieldTagHelper : TagHelper
{
    [HtmlAttributeName("id")]
    public string Id { get; set; } = "";

    [HtmlAttributeName("toggle-id")]
    public string ToggleId { get; set; } = "";

    [HtmlAttributeName("label")]
    public string Label { get; set; } = "";

    /// <summary>The label of the button that shows the password, which is its tooltip.</summary>
    [HtmlAttributeName("show-label")]
    public string ShowLabel { get; set; } = "";

    [HtmlAttributeName("max-length")]
    public int MaxLength { get; set; }

    /// <summary><c>new-password</c> where one is chosen, <c>current-password</c> where it is entered.</summary>
    [HtmlAttributeName("autocomplete")]
    public string Autocomplete { get; set; } = "current-password";

    /// <summary>The id of the element that tells more about the field (a hint, an error).</summary>
    [HtmlAttributeName("described-by")]
    public string? DescribedBy { get; set; }

    /// <summary>More classes for the label (<c>mb-0</c> where the space between is the layout's).</summary>
    [HtmlAttributeName("label-class")]
    public string? LabelClass { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        HtmlEncoder encoder = HtmlEncoder.Default;
        output.TagName = null;

        string labelClasses = "form-label" + (LabelClass is null ? "" : " " + LabelClass);
        string describedBy = DescribedBy is null ? "" : $" aria-describedby=\"{encoder.Encode(DescribedBy)}\"";
        string showLabel = encoder.Encode(ShowLabel);

        _ = output.Content.AppendHtml($"<label class=\"{encoder.Encode(labelClasses)}\" for=\"{encoder.Encode(Id)}\">{encoder.Encode(Label)}</label>");
        _ = output.Content.AppendHtml(
            $"<div class=\"input-group\"><input type=\"password\" id=\"{encoder.Encode(Id)}\" class=\"form-control\" maxlength=\"{MaxLength}\" "
            + $"autocomplete=\"{encoder.Encode(Autocomplete)}\" spellcheck=\"false\"{describedBy}/>"
            + $"<button type=\"button\" id=\"{encoder.Encode(ToggleId)}\" class=\"btn btn-outline-secondary\" aria-pressed=\"false\" "
            + $"title=\"{showLabel}\" aria-label=\"{showLabel}\"><i class=\"fa-regular fa-eye\"></i></button></div>");
    }
}
