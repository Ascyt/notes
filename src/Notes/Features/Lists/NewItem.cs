using System.Text;
using Notes.Features.Lists.Fields;
using Notes.Features.Markdown.Fields;

namespace Notes.Features.Lists;

/// <summary>What a file that is made in a list begins with (docs/usage/lists.md, A new item): a heading for its name, and the fields.</summary>
public static class NewItem
{
    private const string Heading = "# ";

    /// <summary>What leads the editor to where the name of the item is written (editor-start-position.ts).</summary>
    public const string StartOfName = "#line=1&column=3";

    public static string TextFor(ListDefinition definition)
    {
        StringBuilder text = new(Heading + "\n");
        // Fields of one line are directly below each other, which shows them together. The heading and longer ones are set apart.
        bool isApart = true;
        foreach (ListField field in definition.Fields)
        {
            if (isApart || field.Type.TakesLongerValues)
                _ = text.Append('\n');
            _ = text.Append(Written(field));
            isApart = field.Type.TakesLongerValues;
        }
        return text.ToString();
    }

    /// <summary>The field as a new item has it: with its defaults, or empty. Several longer values are set apart by blank lines.</summary>
    internal static string Written(ListField field)
        => string.Join(field.Type.TakesLongerValues ? "\n" : "", (field.Defaults.Count > 0 ? field.Defaults : [""])
            .Select(value => FieldValue.Written(field.Name, value, field.Type.TakesLongerValues)));
}
