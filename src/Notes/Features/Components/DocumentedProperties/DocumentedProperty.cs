using System.Text.Json;

namespace Notes.Features.Components.DocumentedProperties;

/// <summary>What a <see cref="DocumentedProperty"/> is in the JSON it is part of.</summary>
public enum DocumentedPlace
{
    /// <summary>A property with a name of its own, or the whole JSON.</summary>
    Named,
    /// <summary>What each property has whose name is up to who writes it (a field of a list, a redirect).</summary>
    AnyName,
    /// <summary>What each item of an array is.</summary>
    EachItem
}

/// <summary>One of the values that a property takes.</summary>
/// <param name="Json">As it is written.</param>
/// <param name="Description">What it means, or null if the schema doesn't say.</param>
public sealed record DocumentedValue(string Json, string? Description);

/// <summary>
/// A property of a JSON that is written in the app, with everything in it, as it is documented next to its editor
/// (<see cref="_DocumentedProperties"/>). Made from the JSON Schema the editor has, so that a new property is documented by itself.
/// </summary>
/// <param name="Name">"" where the place has none.</param>
/// <param name="Type">Such as <c>string | null</c> or <c>array of object</c>.</param>
/// <param name="Description">What it does, the values it takes, and what counts without it.</param>
/// <param name="IsRequired">Whether it can't be left out.</param>
/// <param name="Values">The values it takes, if those are only some and the description doesn't have them.</param>
/// <param name="Properties">What can be in it: in an object, or in each object of an array.</param>
public sealed record DocumentedProperty(string Name, DocumentedPlace Place, string Type, string Description, bool IsRequired,
    IReadOnlyList<DocumentedValue> Values, IReadOnlyList<DocumentedProperty> Properties)
{
    /// <summary>The whole JSON that the schema (as JSON) describes.</summary>
    public static DocumentedProperty Of(string schema)
    {
        using JsonDocument document = JsonDocument.Parse(schema);
        return new SchemaReader(document.RootElement).Read("", DocumentedPlace.Named, document.RootElement, isRequired: false);
    }

    /// <summary>Reads what the app's schemas are written with. (A schema that contains itself would never end; there is none.)</summary>
    private sealed class SchemaReader(JsonElement root)
    {
        public DocumentedProperty Read(string name, DocumentedPlace place, JsonElement schema, bool isRequired)
        {
            string description = DescriptionOf(schema);
            return new(name, place, string.Join(" | ", TypesOf(schema)), description, isRequired, ValuesOfAny(schema, description), [.. InnerOf(schema)]);
        }

        /// <summary>The schemas it is one of (<c>anyOf</c>, <c>oneOf</c>), or it alone, each in place of a reference to it.</summary>
        private IEnumerable<JsonElement> AlternativesOf(JsonElement schema)
        {
            if (schema.TryGetProperty("$ref", out JsonElement reference))
                schema = reference.GetString()!.Split('/').Skip(1).Aggregate(root, (element, key) => element.GetProperty(key));
            // (With a type of its own, they only say more about it, such as which properties go together)
            return !schema.TryGetProperty("type", out _) && (schema.TryGetProperty("anyOf", out JsonElement several) || schema.TryGetProperty("oneOf", out several))
                ? several.EnumerateArray().SelectMany(AlternativesOf) : [schema];
        }

        /// <summary>Its own, which comes before that of what it refers to or is one of.</summary>
        private string DescriptionOf(JsonElement schema)
            => AlternativesOf(schema).Prepend(schema)
                .Select(described => described.TryGetProperty("description", out JsonElement description) ? description.GetString() : null)
                .FirstOrDefault(description => description is not null) ?? "";

        /// <summary>The types it can have, each once, <c>null</c> last.</summary>
        private string[] TypesOf(JsonElement schema)
            => [.. AlternativesOf(schema).SelectMany(TypesOfOne).Distinct().OrderBy(type => type == "null")];

        private IEnumerable<string> TypesOfOne(JsonElement schema)
        {
            if (schema.TryGetProperty("enum", out JsonElement values))
                return values.EnumerateArray().Select(value => value.ValueKind switch
                {
                    JsonValueKind.String => "string",
                    JsonValueKind.Number => "number",
                    JsonValueKind.Null => "null",
                    _ => "boolean"
                });
            if (!schema.TryGetProperty("type", out JsonElement type))
                return [];
            IEnumerable<string> names = type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(name => name.GetString()!) : [type.GetString()!];
            return names.Select(name => name switch
            {
                "integer" => "number",
                "array" => ArrayType(schema),
                _ => name
            });
        }

        private string ArrayType(JsonElement schema)
        {
            string[] items = schema.TryGetProperty("items", out JsonElement item) ? TypesOf(item) : [];
            return items.Length switch
            {
                0 => "array",
                1 => "array of " + items[0],
                _ => $"array of ({string.Join(" | ", items)})"
            };
        }

        /// <summary>Those of what it is one of, unless that can be an object: its properties say more.</summary>
        private IReadOnlyList<DocumentedValue> ValuesOfAny(JsonElement schema, string description)
        {
            JsonElement[] all = [.. AlternativesOf(schema)];
            return all.Any(one => one.TryGetProperty("properties", out _)) ? [] : [.. all.SelectMany(one => ValuesOf(one, description))];
        }

        private static IReadOnlyList<DocumentedValue> ValuesOf(JsonElement schema, string description)
        {
            if (!schema.TryGetProperty("enum", out JsonElement values))
                return [];
            string?[] meanings = schema.TryGetProperty("enumDescriptions", out JsonElement described) ? [.. described.EnumerateArray().Select(text => text.GetString())] : [];
            // (null is said by the type)
            DocumentedValue[] all = [.. values.EnumerateArray().Index().Where(value => value.Item.ValueKind != JsonValueKind.Null)
                .Select(value => new DocumentedValue(value.Item.GetRawText(), meanings.ElementAtOrDefault(value.Index)))];
            return meanings.Length == 0 && all.All(value => description.Contains(value.Json, StringComparison.Ordinal)) ? [] : all;
        }

        private IEnumerable<DocumentedProperty> InnerOf(JsonElement schema)
        {
            HashSet<string> ownValues = [.. AlternativesOf(schema).SelectMany(one => ValuesOf(one, "")).Select(value => value.Json)];
            foreach (JsonElement one in AlternativesOf(schema))
            {
                if (one.TryGetProperty("properties", out JsonElement properties))
                {
                    string[] required = one.TryGetProperty("required", out JsonElement names) ? [.. names.EnumerateArray().Select(name => name.GetString()!)] : [];
                    foreach (JsonProperty property in properties.EnumerateObject())
                        yield return Read(property.Name, DocumentedPlace.Named, property.Value, required.Contains(property.Name));
                }
                if (one.TryGetProperty("additionalProperties", out JsonElement any) && any.ValueKind == JsonValueKind.Object)
                    yield return Read("", DocumentedPlace.AnyName, any, isRequired: false);
                if (one.TryGetProperty("items", out JsonElement item))
                {
                    // An array of objects has what each of them has. Anything else is only worth a line if there is something to say about it
                    DocumentedProperty each = Read("", DocumentedPlace.EachItem, item, isRequired: false);
                    if (each.Properties.Count > 0)
                        foreach (DocumentedProperty property in each.Properties)
                            yield return property;
                    // (Where it may also be one of the same values alone, they are said there)
                    else if (each.Description != "" || each.Values.Any(value => !ownValues.Contains(value.Json)))
                        yield return each;
                }
            }
        }
    }
}
