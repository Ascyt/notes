using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace Notes.Features.Fragments;

/// <summary>Makes the answer to a request for a fragment: its HTML alone, without the layout, and never from a cache.</summary>
public sealed class FragmentAnswers(IModelMetadataProvider modelMetadata)
{
    /// <summary>The parameter that asks for one.</summary>
    public const string Parameter = "fragment";

    public IActionResult Of(HttpContext context, FragmentView? view)
    {
        if (view is null)
            return new NotFoundResult();

        // What it shows (who has what open, what may be done) is only true now, and only for this user
        context.Response.Headers.CacheControl = "no-store";
        return new PartialViewResult
        {
            ViewName = view.ViewName,
            ViewData = new ViewDataDictionary(modelMetadata, new ModelStateDictionary()) { Model = view.Model }
        };
    }
}
