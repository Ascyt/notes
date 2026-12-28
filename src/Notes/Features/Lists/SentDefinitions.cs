using System.Security.Claims;
using Notes.Features.Auth;
using Notes.Features.Configuration;

namespace Notes.Features.Lists;

/// <summary>A definition that a user wants to save.</summary>
/// <param name="Definition">With the fields it has or takes. Null if it is wrong, or if its fields can't be found, as before.</param>
/// <param name="Errors">Why it can't be saved.</param>
public sealed record SentDefinition(ListDefinition? Definition, IReadOnlyList<string> Errors)
{
    public string ErrorText => ParseResult<ListDefinition>.Failed(Errors).ErrorText;
}

/// <summary>Checks the definitions that users send (docs/development/security-specification.md, The definition of a list).</summary>
public sealed class SentDefinitions(ListDefinitionReader reader, ListDefinitionStore definitions, AccessTree tree, ListTexts texts)
{
    /// <param name="physicalDirectory">The directory it is for.</param>
    public SentDefinition Read(ClaimsPrincipal user, string physicalDirectory, string text)
    {
        ParseResult<WrittenDefinition> read = reader.Read(text);
        if (read.Value is not { } written)
            return new SentDefinition(null, read.Errors);
        ListDefinition? definition = definitions.DefinitionWith(physicalDirectory, written);
        // A path that is saved already isn't looked at again. Any other is answered the same whatever is wrong with it, as that would tell
        // what is there.
        return written.FieldsFrom is not { } from || definitions.WrittenIn(physicalDirectory)?.FieldsFrom == from
            || (definition is not null && tree.CanOpen(user, definitions.SourceOf(physicalDirectory, written)!))
                ? new SentDefinition(definition, [])
                : new SentDefinition(null, [texts.NoListToTakeFrom(ListDefinitionReader.FieldsFromKey, from)]);
    }
}
