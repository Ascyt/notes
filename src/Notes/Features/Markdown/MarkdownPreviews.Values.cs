using System.Diagnostics;
using Notes.Features.Lists;
using Notes.Features.Markdown.Fields;
using Notes.Features.Markdown.References;
using Notes.Features.Markdown.Rendering;

namespace Notes.Features.Markdown;

// What references show of other entries (the value of a field, a title) may have references of its own, which show there what they show in their file
public sealed partial class MarkdownPreviews
{
    /// <summary>How many values with references in them are put together for one text, with those inside of others.</summary>
    public const int MostValues = 1000;

    /// <summary>What a title is written as the field of, to be read as one. (No list says anything about it, as these aren't asked for a title.)</summary>
    private const string TitleField = "title";

    /// <summary>For <see cref="MarkdownRenderer.PlainValueOf"/>.</summary>
    private sealed record ValueKey(string SourceHash, string References, string Lists);

    /// <summary>What was done of <see cref="MostValues"/> and <see cref="MostTime"/> for one text.</summary>
    private sealed class ValuesDone
    {
        private readonly long _started = Stopwatch.GetTimestamp();
        private int _count;

        public bool MayDoAnother() => ++_count <= MostValues && Stopwatch.GetElapsedTime(_started) < MostTime;
    }

    /// <summary>The values that something is inside of, from the outermost one in.</summary>
    private sealed record ValuesAround(IReadOnlyList<(string PhysicalPath, string? Field)> Values, ValuesDone Done)
    {
        public ValuesAround() : this([], new ValuesDone())
        {
        }

        /// <summary>The same with one more, or null where it can't go in: it would never end, or is too deep or too much.</summary>
        public ValuesAround? With(WrittenValue value, int mostDeep)
            => Values.Count < mostDeep && !Values.Contains((value.PhysicalPath, value.Field)) && Done.MayDoAnother()
                ? this with { Values = [.. Values, (value.PhysicalPath, value.Field)] } : null;
    }

    /// <summary>
    /// The value with what the references in it show, or null for nothing that fits into a line. Asked in the request of the reader, as <see
    /// cref="RenderAsync"/> is.
    /// </summary>
    /// <param name="page">The page that the value is shown on.</param>
    public Task<string?> ShownAsync(ReferenceValue value, MarkdownPage page) => ShownAsync(value, page, new ValuesAround());

    private async Task<string?> ShownAsync(ReferenceValue value, MarkdownPage page, ValuesAround around)
    {
        if (resolver is null || value.Written is not { } written)
            return value.Text;
        SourceFile file = resolver.PageFileOf(written.PhysicalPath);
        string[] fields = [.. written.Texts.Select(text => FieldValue.Written(written.Field ?? TitleField, text, isLonger: false))];
        if (!fields.Any(field => MayHaveReferences(new MarkdownSource(field, file))) || around.With(written, limits.MaxInplaceDepth) is not { } inside)
            return value.Text;

        MarkdownPage own = new(written.PhysicalPath, page.Reader, page.SiteHost, page.RawQuery)
        {
            OnlyPutsLinesInPlace = true, Fields = written.FieldsOfFile(), ShowsFieldsByLists = written.Field is not null
        };
        List<string> shown = [];
        foreach (string field in fields)
        {
            if (await PlainValueOfAsync(field, own, inside) is not { } text)
                return value.Text;
            shown.Add(text);
        }
        return ReferenceValues.IfFits(string.Join(ReferenceValues.Between, shown));
    }

    /// <summary>Null if it can't be told: it takes too long, or can't be read.</summary>
    private async Task<string?> PlainValueOfAsync(string field, MarkdownPage page, ValuesAround around)
    {
        if (await PrepareAsync(field, page, around) is not { } prepared)
            return null;
        IReadOnlyDictionary<string, ListDefinition>? lists = items?.DefinitionsFor(prepared.Source, page);
        ValueKey key = new(prepared.SourceHash, prepared.ReferencesHash, lists is { Count: > 0 } ? HashOf(lists) : "");
        return await _queue.DoOnceAsync(key, prepared.Source.Text.Length, () =>
        {
            try
            {
                return MarkdownRenderer.PlainValueOf(prepared.Source, MostTime, prepared.References, lists);
            }
            catch (Exception e)
            {
                logger.LogInformation(e, "The references in a value could not be shown, and stay as they are written");
                return null;
            }
        });
    }
}
