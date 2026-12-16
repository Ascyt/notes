using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Notes.Features.Components.Buttons;
using Notes.Features.Components.Fields;
using Notes.Features.Components.Modal;
using Notes.Features.Components.Progress;

namespace Notes.Tests.Unit.Interface;

/// <summary>What the tag helpers of the components make of their attributes (the structure the scripts and the screen readers rely on, not its look).</summary>
public sealed class ComponentTagHelperTests
{
    // Runs a tag helper on an element the way a view would, and gives what it writes
    private static async Task<string> Render(TagHelper helper, string tag, TagHelperAttributeList? attributes = null, string childContent = "")
    {
        attributes ??= [];
        TagHelperContext context = new(tag, attributes, new Dictionary<object, object>(), "test");
        TagHelperOutput output = new(tag, attributes, (_, _) =>
        {
            DefaultTagHelperContent content = new();
            _ = content.AppendHtml(childContent);
            return Task.FromResult<TagHelperContent>(content);
        });
        await helper.ProcessAsync(context, output);
        // What the compiled view does too: what is inside stays, unless the tag helper made the content itself
        if (!output.IsContentModified)
            output.Content.SetHtmlContent(await output.GetChildContentAsync());

        using StringWriter writer = new();
        output.WriteTo(writer, HtmlEncoder.Default);
        return writer.ToString();
    }

    // ---- Buttons

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task A_button_without_a_reason_can_be_used(string? reason)
    {
        string html = await Render(new ActionLabelTagHelper { Label = "Save", DisabledReason = reason }, "button");

        Assert.Contains("aria-disabled=\"false\"", html);
        Assert.DoesNotContain("data-disabled-reason", html);
    }

    [Fact]
    public async Task A_button_with_a_reason_is_disabled_and_says_why()
    {
        string html = await Render(new ActionLabelTagHelper { Label = "Save", DisabledReason = "Nothing to save." }, "button");

        Assert.Contains("aria-disabled=\"true\"", html);
        Assert.Contains("data-disabled-reason=\"Nothing to save.\"", html);
        Assert.Contains("data-label=\"Save\"", html);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task Only_a_button_of_an_icon_alone_is_labelled_for_screen_readers(bool isIconOnly, bool hasLabel)
    {
        string html = await Render(new ActionLabelTagHelper { Label = "Save", IsIconOnly = isIconOnly }, "button");

        Assert.Equal(hasLabel, html.Contains("aria-label=\"Save\""));
    }

    [Fact]
    public async Task An_icon_comes_with_the_spinner_that_replaces_it()
    {
        string html = await Render(new ButtonIconTagHelper { Icon = "fa-solid fa-lock" }, "button-icon");

        Assert.Contains("fa-solid fa-lock btn-icon", html);
        Assert.Contains("btn-spinner d-none", html);
        Assert.DoesNotContain("spinner-border-sm", html);
    }

    [Fact]
    public async Task Without_an_icon_what_is_inside_is_what_the_spinner_replaces()
    {
        string html = await Render(new ButtonIconTagHelper { IsSmall = true }, "button-icon", childContent: "Newer");

        Assert.Contains("<span class=\"btn-icon\">Newer</span>", html);
        Assert.Contains("spinner-border-sm", html);
    }

    // ---- Progress bars

    [Fact]
    public async Task A_bar_with_a_percent_says_how_far_it_is_and_one_without_says_nothing()
    {
        string started = await Render(new ProgressBarTagHelper { Label = "Working", Percent = 40 }, "progress-bar");
        string unknown = await Render(new ProgressBarTagHelper { Label = "Working" }, "progress-bar");

        Assert.Contains("aria-valuenow=\"40\"", started);
        Assert.Contains("width: 40%", started);
        Assert.DoesNotContain("aria-valuenow", unknown);
        Assert.DoesNotContain("width", unknown);
    }

    [Fact]
    public async Task A_bar_keeps_the_classes_and_ids_the_view_gave_it()
    {
        TagHelperAttributeList attributes = new() { { "id", "frame" }, { "class", "mt-3" } };
        string html = await Render(new ProgressBarTagHelper { Label = "Working", BarId = "bar", IsStriped = true }, "progress-bar", attributes);

        Assert.Contains("id=\"frame\"", html);
        Assert.Contains("id=\"bar\"", html);
        Assert.Contains("progress mt-3", html);
        Assert.Contains("progress-bar-animated", html);
    }

    [Fact]
    public async Task An_inline_bar_is_made_of_spans()
    {
        string html = await Render(new ProgressBarTagHelper { Label = "Working", IsInline = true }, "progress-bar");

        Assert.DoesNotContain("<div", html);
        Assert.StartsWith("<span", html);
    }

    // ---- Password fields

    [Fact]
    public async Task A_password_field_is_labelled_and_its_button_toggles_it()
    {
        string html = await Render(new PasswordFieldTagHelper
        {
            Id = "pw", ToggleId = "pw-toggle", Label = "Password", ShowLabel = "Show", MaxLength = 72, DescribedBy = "pw-hint"
        }, "password-field");

        Assert.Contains("for=\"pw\"", html);
        Assert.Contains("type=\"password\" id=\"pw\"", html);
        Assert.Contains("maxlength=\"72\"", html);
        Assert.Contains("aria-describedby=\"pw-hint\"", html);
        Assert.Contains("id=\"pw-toggle\"", html);
        Assert.Contains("aria-pressed=\"false\"", html);
    }

    // ---- Dialogs

    [Fact]
    public async Task A_dialog_is_labelled_by_its_title()
    {
        string html = await Render(new ModalTagHelper(null!) { Id = "sample-modal", Title = "A title" }, "modal");

        Assert.Contains("aria-labelledby=\"sample-modal-title\"", html);
        Assert.Contains("id=\"sample-modal-title\"", html);
    }

    [Fact]
    public async Task A_dialog_has_its_X_only_where_it_is_given_a_label()
    {
        string with = await Render(new ModalTagHelper(null!) { Id = "a", Title = "T", CloseLabel = "Close" }, "modal");
        string without = await Render(new ModalTagHelper(null!) { Id = "a", Title = "T" }, "modal");

        Assert.Contains("btn-close", with);
        Assert.DoesNotContain("btn-close", without);
    }

    [Fact]
    public async Task A_dialog_that_is_left_by_its_buttons_only_has_a_static_backdrop()
    {
        string html = await Render(new ModalTagHelper(null!) { Id = "a", Title = "T", HasStaticBackdrop = true }, "modal");

        Assert.Contains("data-bs-backdrop=\"static\"", html);
        Assert.Contains("data-bs-keyboard=\"false\"", html);
    }

    [Fact]
    public async Task A_dialog_keeps_the_attributes_the_view_gave_it_and_encodes_its_title()
    {
        TagHelperAttributeList attributes = new() { { "data-kind", "file" } };
        string html = await Render(new ModalTagHelper(null!) { Id = "a", Title = "<b>T</b>" }, "modal", attributes);

        Assert.Contains("data-kind=\"file\"", html);
        Assert.DoesNotContain("<b>", html);
    }

    [Fact]
    public async Task A_dialog_without_a_form_has_none_and_one_with_has_it_as_its_content()
    {
        string plain = await Render(new ModalTagHelper(null!) { Id = "a", Title = "T" }, "modal");
        string form = await Render(new ModalTagHelper(null!) { Id = "a", Title = "T", FormId = "the-form" }, "modal");

        Assert.DoesNotContain("<form", plain);
        Assert.Contains("<form", form);
        Assert.Contains("id=\"the-form\"", form);
    }

    [Fact]
    public async Task The_cancel_button_of_a_footer_closes_the_dialog()
    {
        string html = await Render(new ModalFooterTagHelper { CancelLabel = "Cancel" }, "modal-footer", childContent: "<button id=\"confirm\"></button>");

        Assert.Contains("data-bs-dismiss=\"modal\"", html);
        Assert.True(html.IndexOf("data-bs-dismiss", StringComparison.Ordinal) < html.IndexOf("id=\"confirm\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_footer_without_a_cancel_label_has_only_what_is_inside()
    {
        string html = await Render(new ModalFooterTagHelper(), "modal-footer", childContent: "<button id=\"only\"></button>");

        Assert.DoesNotContain("data-bs-dismiss", html);
        Assert.Contains("id=\"only\"", html);
    }
}
