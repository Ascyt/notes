using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Notes.Features.Components;

internal static class TagHelperOutputExtensions
{
    /// <summary>
    /// Puts classes before those that the view gave the element itself (<c>class="mt-3"</c>), so that a tag helper's own look comes first
    /// and the view only adds to it.
    /// </summary>
    public static void AddClass(this TagHelperOutput output, string classes)
    {
        HtmlContentBuilder merged = new();
        _ = merged.Append(classes);
        if (output.Attributes.TryGetAttribute("class", out TagHelperAttribute? given))
        {
            _ = merged.Append(" ");
            // (What a view wrote with an expression in it is content already; plain text still has to be encoded)
            _ = given.Value is IHtmlContent content ? merged.AppendHtml(content) : merged.Append(given.Value?.ToString() ?? "");
        }
        output.Attributes.SetAttribute("class", merged);
    }
}
