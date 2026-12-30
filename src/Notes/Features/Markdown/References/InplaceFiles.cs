using System.Text;
using Notes.Features.Editor.Live;
using Notes.Features.Helpers;
using Notes.Features.Keywords;
using Notes.Features.Lists;
using Notes.Features.Lists.Fields;
using Notes.Features.Markdown.Fields;
using Notes.Features.Markdown.Rendering;
using Notes.Features.Markdown.Titles;

namespace Notes.Features.Markdown.References;

/// <summary>A text with the files in it that its references put there.</summary>
/// <param name="WithoutSection">The references to a section that the file they lead to doesn't have.</param>
/// <param name="Parts">What each of the files has in it that it may mention itself, by their virtual paths.</param>
public sealed record StitchedText(MarkdownSource Source, IReadOnlySet<WrittenReference> WithoutSection, IReadOnlyDictionary<string, FileParts> Parts);

/// <summary>
/// Puts the files that a text has references of the type <c>inplace</c> to into it, before it is rendered (docs/usage/references.md, In
/// place). What isn't put in (it leads nowhere, puts in itself, is too much) stays as it is written, and is rendered as a link or in red.
/// </summary>
/// <remarks>Whether the reader may see a file is asked of <see cref="ReferenceResolver"/> for each one, so it is to be asked in their request.</remarks>
public sealed class InplaceFiles(ReferenceResolver resolver, LiveDocuments documents, ItemsInText items, LimitsConfig limits, ILogger<InplaceFiles> logger)
{
    /// <summary>How many files are put into one text, together with those inside of others.</summary>
    public const int MostFiles = 100;

    /// <param name="find">Finds the references and sections of a text.</param>
    /// <returns>The text with the files in it, or null if looking for references takes too long.</returns>
    public async Task<StitchedText?> PutInAsync(MarkdownSource source, MarkdownPage page, Func<MarkdownSource, Task<ReferencesFound>> find)
    {
        Stitching stitching = new(this, resolver, items, limits, ReadAsync, page, find, Encoding.UTF8.GetByteCount(source.Text));
        if (!await stitching.AddPageAsync(source))
            return null;
        return new StitchedText(stitching.HasFiles ? stitching.ToSource(source.Parts[0].File) : source, stitching.WithoutSection, stitching.Parts);
    }

    /// <summary>Whether the reference may be one that a file is put in the place of, as far as can be told without knowing where it leads.</summary>
    /// <param name="directory">The virtual path of the directory of the file it is written in.</param>
    public bool MayBePutIn(FoundReference reference, string directory, MarkdownPage page)
        => reference.CanBeReplaced && AsDefined(reference, directory, page) is { } defined && resolver.MayBeInplace(directory, defined);

    /// <summary>The reference with the type its field gives it, or null for one that its field doesn't show as a reference.</summary>
    private EntryReference? AsDefined(FoundReference reference, string directory, MarkdownPage page)
        => ItemReferences.AsDefined(reference.Reference, items.FieldOf(directory, reference.Field, page), reference.Field);

    /// <summary>The text of the file as its own page shows it, or null if it can't be put in.</summary>
    private async Task<string?> ReadAsync(string physicalPath, long mostBytes)
    {
        try
        {
            // (Looked at first, so that nothing large is read only to be left out)
            return new FileInfo(physicalPath).Length > mostBytes ? null : await documents.CurrentTextOfAsync(physicalPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // (Gone meanwhile, also with the archived directory it is in, which was zipped)
            logger.LogInformation(e, "A file could not be put in place in another");
            return null;
        }
    }

    /// <summary>How much is read of all files for one text: as much as may be rendered, this many times.</summary>
    private const int MostReadFactor = 4;

    /// <summary>How large a file may be that is only put in if it is a single line: with room for characters of several bytes, and empty lines.</summary>
    private const int MostBytesOfLine = 8 * FieldValue.MostKept;

    private static readonly System.Buffers.SearchValues<char> LineBreaks = System.Buffers.SearchValues.Create("\r\n");

    /// <summary>A reference that something is being put in the place of: the file it is in, and where in it.</summary>
    private sealed record Opened(string PhysicalPath, int Position);

    /// <summary>One text that is being put together.</summary>
    /// <param name="bytes">How large the text of the page's file is.</param>
    private sealed class Stitching(InplaceFiles files, ReferenceResolver resolver, ItemsInText items, LimitsConfig limits, Func<string, long, Task<string?>> readAsync, MarkdownPage page,
        Func<MarkdownSource, Task<ReferencesFound>> find, long bytes)
    {
        private readonly StringBuilder _text = new();
        private readonly List<SourcePart> _parts = [];
        private readonly List<SectionExtent> _values = [];
        private readonly List<ColoredExtent> _colors = [];
        private readonly Dictionary<string, string> _texts = new(StringComparer.Ordinal);
        private readonly Dictionary<WrittenReference, ReferenceTarget?> _targets = [];
        private long _bytes = bytes;
        private readonly Dictionary<string, ReferencesFound> _found = new(StringComparer.Ordinal);
        private readonly HashSet<WrittenReference> _withoutSection = [];
        private long _charactersRead;
        private int _filesIn, _tried;
        private TimeSpan _took = TimeSpan.Zero;

        private readonly Dictionary<string, FileParts> _fileParts = new(StringComparer.OrdinalIgnoreCase);

        public bool HasFiles => _filesIn > 0;
        public IReadOnlyDictionary<string, FileParts> Parts => _fileParts;
        public IReadOnlySet<WrittenReference> WithoutSection => _withoutSection;

        public MarkdownSource ToSource(SourceFile file)
            => new(_text.ToString(), _parts.Count > 0 ? _parts : [new SourcePart(0, file, 1, 1)], [.. _values.OrderBy(value => value.Start)], _colors);

        /// <summary>Adds the text of the page's file, with what is put in place in it. False if finding that takes too long.</summary>
        public Task<bool> AddPageAsync(MarkdownSource source)
        {
            SourceFile file = source.Parts[0].File;
            // (A text of only some fields isn't the file, which may still be put in: it is known by no path)
            string path = page.Fields is null ? page.PhysicalPath : "";
            _texts[path] = source.Text;
            if (page.Fields is { } fields && file.Path is not null)
                _fileParts[file.Path] = FileParts.OfFields(fields);
            return AddAsync(path, source.Text, source.Parts[0].File, new SectionExtent(0, source.Text.Length), []);
        }

        /// <summary>Adds a part of the text of a file, with what is put in place in it. False if finding that takes too long.</summary>
        /// <param name="around">The references that this is being put in the place of, one inside the other.</param>
        private async Task<bool> AddAsync(string physicalPath, string text, SourceFile file, SectionExtent extent, IReadOnlyList<Opened> around)
        {
            if (await FindInAsync(physicalPath, text, file) is not { } found)
                return false;
            List<FoundReference> wanted = [.. found.References
                .Where(reference => files.MayBePutIn(reference, file.Directory, page)
                    && reference.Start >= extent.Start && reference.End <= extent.End)
                .OrderBy(reference => reference.Start)];
            LookUp(wanted, file);

            bool isAtLineStart = _text.Length == 0 || _text[^1] is '\r' or '\n';
            PartAdder adder = new(_text, _parts, text, file);
            adder.Skip(extent.Start);
            foreach (FoundReference reference in wanted)
            {
                WrittenReference written = reference.Reference.In(file);
                IReadOnlyList<Opened> opened = [.. around, new Opened(physicalPath, reference.Start)];
                if (reference.Start < adder.Position || _targets.GetValueOrDefault(written) is not { ShownFile: { } shownFile, Variable: null } target
                    || !IsInplace(reference, target, file.Directory, out bool isValue, out KeywordColor? color)
                    // (A field is only one at the start of a line, where the text it is in may not have been put)
                    || (isValue && !isAtLineStart && text.AsSpan(extent.Start, reference.Start - extent.Start).IndexOfAny('\r', '\n') < 0)
                    || _filesIn >= MostFiles || opened.Count > limits.MaxInplaceDepth || ++_tried > MarkdownPreviews.MostPaths)
                    continue;

                (int start, int end) = target.Keyword is { IncludeWhitespace: false } && !isValue
                    ? (reference.Start - reference.SpaceBefore, reference.End + reference.SpaceAfter) : (reference.Start, reference.End);
                int referenceBytes = Encoding.UTF8.GetByteCount(text.AsSpan(reference.Start, reference.End - reference.Start));
                long room = limits.MaxRenderedMarkdownBytes - _bytes + referenceBytes - (isValue ? ValueStart.Length + ValueEnd.Length : 0);
                if (!MarkdownTitles.IsMarkdown(shownFile))
                {
                    string image = ImageOf(target, shownFile);
                    if (Encoding.UTF8.GetByteCount(image) > room)
                        continue;
                    Take(Encoding.UTF8.GetByteCount(image) - referenceBytes);
                    adder.AddUpTo(start);
                    if (isValue)
                        StartValue(adder);
                    adder.AddInstead(image);
                    if (isValue)
                        EndValue(adder);
                    adder.Skip(end);
                    continue;
                }

                SourceFile shownSource = resolver.SourceFileOf(shownFile);
                string? section = target.Section;
                // (Of a section, only its own size counts, which isn't known before)
                long most = section is not null ? limits.MaxRenderedMarkdownBytes : page.OnlyPutsLinesInPlace ? Math.Min(room, MostBytesOfLine) : room;
                if (await TextOfAsync(shownFile, most) is not { } content)
                    continue;
                IReadOnlyList<SectionExtent>? extents = [new SectionExtent(0, content.Length)];
                if (section is not null)
                {
                    if (await FindInAsync(shownFile, content, shownSource) is not { } inContent)
                        return false;
                    if (!inContent.Sections.TryGetValue(section, out extents))
                    {
                        _ = _withoutSection.Add(written);
                        continue;
                    }
                }
                // What a reference is in itself can't be put in its place: it would never end
                if (opened.Any(open => open.PhysicalPath == shownFile && (section is null
                        || extents.Any(part => open.Position >= part.Start && open.Position < part.End))))
                    continue;
                extents = [.. extents.Select(part => WithoutLineBreaksAround(content, part))];
                if (page.OnlyPutsLinesInPlace && !IsLine(content, extents))
                    continue;
                // The values of a field are each on a line of their own, or paragraphs if one of them has several lines
                string between = extents.Any(part => content.AsSpan(part.Start, part.End - part.Start).ContainsAny('\r', '\n')) ? "\n\n" : "\n";
                int contentBytes = extents.Sum(part => Encoding.UTF8.GetByteCount(content.AsSpan(part.Start, part.End - part.Start)))
                    + between.Length * Math.Max(0, extents.Count - 1);
                if (contentBytes > room)
                    continue;

                Take(contentBytes - referenceBytes);
                adder.AddUpTo(start);
                if (isValue)
                    StartValue(adder);
                int contentStart = _text.Length;
                for (int i = 0; i < extents.Count; i++)
                {
                    if (i > 0)
                        adder.AddInstead(between);
                    if (!await AddAsync(shownFile, content, shownSource, extents[i], opened))
                        return false;
                }
                if (color is not null)
                    _colors.Add(new ColoredExtent(new SectionExtent(contentStart, _text.Length), color.Value));
                if (isValue)
                    EndValue(adder);
                adder.Skip(end);
            }
            adder.AddUpTo(extent.End);
            return true;
        }

        /// <param name="isValue">Whether it is all of the value of a field of the type <c>reference</c>, which then is a longer one.</param>
        /// <param name="color">That of the text that is put in, or null for that of the text around it.</param>
        private bool IsInplace(FoundReference reference, ReferenceTarget target, string directory, out bool isValue, out KeywordColor? color)
        {
            ListField? field = ItemReferences.IfReference(items.FieldOf(directory, reference.Field, page), reference.Field);
            isValue = field is not null;
            color = ItemReferences.InplaceColorOf(target, field);
            if (isValue && page.OnlyPutsLinesInPlace)
                return false;
            return ItemReferences.TypeOf(reference.Reference, target, field) == ReferenceType.Inplace
                && (field is null || ItemReferences.LeadsWhereItShould(target, field, directory));
        }

        /// <summary>
        /// Whether what is to be put in is short and on a single line, which means nothing for the lines around it (it could otherwise be the end
        /// of the value that it is put into).
        /// </summary>
        private static bool IsLine(string content, IReadOnlyList<SectionExtent> extents)
            => extents is [{ } only] && only.End - only.Start <= FieldValue.MostKept
                && content[only.Start..only.End] is var line && !line.ContainsAny(LineBreaks)
                && (string.IsNullOrWhiteSpace(line) || FieldValue.IsReadBack("value", line.Trim(), isLonger: true));

        // A value that is put in is on lines of its own, up to one with only "::"
        private const string ValueStart = "\n", ValueEnd = "\n::";
        private readonly Stack<int> _valueStarts = [];

        private void StartValue(PartAdder adder)
        {
            adder.AddInstead(ValueStart);
            _valueStarts.Push(_text.Length);
        }

        private void EndValue(PartAdder adder)
        {
            _values.Add(new SectionExtent(_valueStarts.Pop(), _text.Length + 1));
            adder.AddInstead(ValueEnd);
        }

        private void Take(int bytes)
        {
            _filesIn++;
            _bytes += bytes;
        }

        /// <summary>What is in the text of a file, or null if finding it (with that of the others) takes too long.</summary>
        private async Task<ReferencesFound?> FindInAsync(string physicalPath, string text, SourceFile file)
        {
            if (_found.TryGetValue(physicalPath, out ReferencesFound? known))
                return known;
            ReferencesFound found = _found[physicalPath] = await find(new MarkdownSource(text, file with { Address = null }));
            _took += found.Took;
            if (file.Path is not null)
                _ = _fileParts.TryAdd(file.Path, FileParts.Of(text, found));
            return found.TookTooLong || _took > MarkdownPreviews.MostTime ? null : found;
        }

        /// <summary>Line breaks at the start and the end of what is put in are left out, so that it fits into a line.</summary>
        private static SectionExtent WithoutLineBreaksAround(string text, SectionExtent extent)
        {
            (int start, int end) = (extent.Start, extent.End);
            while (start < end && text[start] is '\r' or '\n')
                start++;
            while (end > start && text[end - 1] is '\r' or '\n')
                end--;
            return new SectionExtent(start, end);
        }

        /// <summary>Finds where the references lead, as many as are looked up of one text (<see cref="MarkdownPreviews.MostPaths"/>).</summary>
        private void LookUp(IReadOnlyList<FoundReference> references, SourceFile file)
        {
            List<WrittenReference> paths = [.. references.Select(reference => reference.Reference.In(file)).Distinct()
                .Where(path => !_targets.ContainsKey(path) && !FileParts.AreMissing(path, _fileParts)).Take(MarkdownPreviews.MostPaths - _targets.Count)];
            if (paths.Count == 0)
                return;
            foreach ((WrittenReference path, ReferenceTarget? target) in resolver.Resolve(paths, page, _fileParts))
                _targets[path] = target;
        }

        private async Task<string?> TextOfAsync(string physicalPath, long mostBytes)
        {
            if (_texts.TryGetValue(physicalPath, out string? known))
                return known;
            // (Large files may be read for small sections of them, but not any number)
            long most = Math.Min(mostBytes, MostReadFactor * (long)limits.MaxRenderedMarkdownBytes - _charactersRead);
            if (await readAsync(physicalPath, most) is not { } text)
                return null;
            _charactersRead += text.Length;
            return _texts[physicalPath] = text;
        }

        /// <summary>The markdown that shows an image, video or audio file, described by its name.</summary>
        private static string ImageOf(ReferenceTarget target, string physicalPath)
        {
            StringBuilder name = new();
            foreach (char c in Path.GetFileName(physicalPath))
                _ = char.IsAsciiLetterOrDigit(c) || c > 127 ? name.Append(c)
                    : char.IsControl(c) || c == ' ' ? name.Append(' ')
                    : name.Append('\\').Append(c);
            return $"![{name}](<{target.Address}>)";
        }
    }
}
