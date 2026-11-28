using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Notes.Features.Components.Modal;

/// <summary>
/// <c>&lt;modal id="…" title="@Texts.Title" close-label="@Texts.Close"&gt;</c>: a Bootstrap dialog, with its frame and its header. What is
/// inside is the body (a <c>.modal-body</c> of the view's own, which may be a form) and a <c>&lt;modal-footer&gt;</c>. Every other attribute
/// (<c>data-…</c>) goes on the dialog itself. The title is labelled by <c>{id}-title</c>.
/// </summary>
[HtmlTargetElement("modal")]
public sealed class ModalTagHelper(IHtmlGenerator htmlGenerator) : TagHelper
{
    [HtmlAttributeName("id")]
    public string Id { get; set; } = "";

    [HtmlAttributeName("title")]
    public string Title { get; set; } = "";

    /// <summary>The classes of an icon before the title (<c>fa-solid fa-lock text-warning</c>).</summary>
    [HtmlAttributeName("title-icon")]
    public string? TitleIcon { get; set; }

    /// <summary>The label of the X in the header, which closes the dialog. Without it there is no X: the dialog is left by its buttons.</summary>
    [HtmlAttributeName("close-label")]
    public string? CloseLabel { get; set; }

    /// <summary>A wider dialog (Bootstrap's <c>modal-lg</c>).</summary>
    [HtmlAttributeName("large")]
    public bool IsLarge { get; set; }

    /// <summary>Scrolls within the screen (the body is long, or may become so).</summary>
    [HtmlAttributeName("scrollable")]
    public bool IsScrollable { get; set; }

    /// <summary>Neither a click beside the dialog nor Escape closes it: it is left by its buttons (a dialog with work going on in it).</summary>
    [HtmlAttributeName("static-backdrop")]
    public bool HasStaticBackdrop { get; set; }

    /// <summary>The dialog stays usable while the page is covered (<c>data-above-busy-overlay</c>, see <c>blockPage</c> in site.ts).</summary>
    [HtmlAttributeName("above-busy-overlay")]
    public bool IsAboveBusyOverlay { get; set; }

    /// <summary>
    /// The dialog is a form with this id, whose submit button is in the footer. Without <see cref="FormPage"/> a script handles the
    /// submission.
    /// </summary>
    [HtmlAttributeName("form-id")]
    public string? FormId { get; set; }

    /// <summary>
    /// The page that the form posts to (<c>/App/Shutdown</c>), as <c>asp-page</c> of a form says it; the antiforgery token is in it as well.
    /// </summary>
    [HtmlAttributeName("form-page")]
    public string? FormPage { get; set; }

    [ViewContext, HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = null!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        string titleId = Id + "-title";

        output.TagName = "div";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.AddClass("modal");
        output.Attributes.SetAttribute("id", Id);
        output.Attributes.SetAttribute("tabindex", "-1");
        output.Attributes.SetAttribute("aria-labelledby", titleId);
        output.Attributes.SetAttribute("aria-hidden", "true");
        if (HasStaticBackdrop)
        {
            output.Attributes.SetAttribute("data-bs-backdrop", "static");
            output.Attributes.SetAttribute("data-bs-keyboard", "false");
        }
        if (IsAboveBusyOverlay)
            output.Attributes.Add(new TagHelperAttribute("data-above-busy-overlay"));

        TagBuilder dialog = new("div");
        dialog.AddCssClass("modal-dialog");
        if (IsScrollable)
            dialog.AddCssClass("modal-dialog-scrollable");
        if (IsLarge)
            dialog.AddCssClass("modal-lg");

        TagBuilder content = ContentElement();
        content.AddCssClass("modal-content");

        _ = output.PreContent.AppendHtml(dialog.RenderStartTag());
        _ = output.PreContent.AppendHtml(content.RenderStartTag());
        // (The token goes into the form, so that the page posts it with the rest)
        if (FormPage is not null && htmlGenerator.GenerateAntiforgery(ViewContext) is { } antiforgery)
            _ = output.PreContent.AppendHtml(antiforgery);
        _ = output.PreContent.AppendHtml(Header(titleId));

        _ = output.PostContent.AppendHtml(content.RenderEndTag());
        _ = output.PostContent.AppendHtml(dialog.RenderEndTag());
    }

    // What the content of the dialog is: a plain box, or a form (so that its submit button and Enter work)
    private TagBuilder ContentElement()
    {
        if (FormPage is not null)
        {
            TagBuilder postingForm = htmlGenerator.GeneratePageForm(ViewContext, FormPage, pageHandler: null, routeValues: null, fragment: null,
                method: "post", htmlAttributes: null);
            if (FormId is not null)
                postingForm.MergeAttribute("id", FormId);
            postingForm.MergeAttribute("novalidate", "novalidate");
            return postingForm;
        }

        if (FormId is null)
            return new TagBuilder("div");

        TagBuilder form = new("form");
        form.MergeAttribute("id", FormId);
        form.MergeAttribute("novalidate", "novalidate");
        return form;
    }

    private TagBuilder Header(string titleId)
    {
        TagBuilder heading = new("h5");
        heading.AddCssClass("modal-title");
        heading.MergeAttribute("id", titleId);
        if (TitleIcon is not null)
        {
            TagBuilder icon = new("i");
            icon.AddCssClass(TitleIcon);
            _ = heading.InnerHtml.AppendHtml(icon);
            _ = heading.InnerHtml.Append(" ");
        }
        _ = heading.InnerHtml.Append(Title);

        TagBuilder header = new("div");
        header.AddCssClass("modal-header");
        _ = header.InnerHtml.AppendHtml(heading);
        if (CloseLabel is not null)
        {
            TagBuilder close = new("button");
            close.AddCssClass("btn-close");
            close.MergeAttribute("type", "button");
            close.MergeAttribute("data-bs-dismiss", "modal");
            close.MergeAttribute("aria-label", CloseLabel);
            _ = header.InnerHtml.AppendHtml(close);
        }
        return header;
    }
}

/// <summary>
/// <c>&lt;modal-footer cancel-label="@Texts.Cancel"&gt;</c>: the footer of a <c>&lt;modal&gt;</c>. With a <c>cancel-label</c> it starts with
/// the button that closes the dialog (Escape), and what is inside (the button that confirms) follows. Other attributes, such as a class,
/// stay on the footer.
/// </summary>
[HtmlTargetElement("modal-footer")]
public sealed class ModalFooterTagHelper : TagHelper
{
    [HtmlAttributeName("cancel-label")]
    public string? CancelLabel { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "div";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.AddClass("modal-footer");
        if (CancelLabel is null)
            return;

        TagBuilder cancel = new("button");
        cancel.AddCssClass("btn btn-secondary");
        cancel.MergeAttribute("type", "button");
        cancel.MergeAttribute("data-bs-dismiss", "modal");
        // Read by the shortcuts script (shortcuts.ts), not by the browser
        cancel.MergeAttribute("key", "Escape");
        _ = cancel.InnerHtml.Append(CancelLabel);
        _ = output.PreContent.AppendHtml(cancel);
    }
}
