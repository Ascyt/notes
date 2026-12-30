using Notes.Features.Configuration;
using Notes.Features.Lists.Fields;

namespace Notes.Features.Lists;

/// <summary>Changes the text of a definition, with everything else in it as it is, comments included.</summary>
public static class ListDefinitionText
{
    /// <summary>
    /// The text without the former names of its fields (<c>renamedFrom</c>): they only count while the definition is saved, and once it is, a
    /// name that is still there would only be in the way of the next change. Those of fields that are taken from another list stay there.
    /// </summary>
    public static string WithoutFormerNames(string text)
        => ConfigText.RemoveProperties(text, path => path is [ListDefinitionReader.FieldsKey, _, ListFieldReader.RenamedFromKey]) ?? text;
}
