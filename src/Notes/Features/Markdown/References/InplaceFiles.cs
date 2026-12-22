using System.Text;
using Notes.Features.Editor.Live;
using Notes.Features.Helpers;
using Notes.Features.Markdown.Rendering;
using Notes.Features.Markdown.Titles;

namespace Notes.Features.Markdown.References;

/// <summary>
/// Puts the files that a text has references of the type <c>inplace</c> to into it, before it is rendered (docs/usage/references.md, In
/// place). What isn't put in (it leads nowhere, puts in itself, is too much) stays as it is written, and is rendered as a link or in red.
/// </summary>
/// <remarks>Whether the reader may see a file is asked of <see cref="ReferenceResolver"/> for each one, so it is to be asked in their request.</remarks>
public sealed class InplaceFiles(ReferenceResolver resolver, LiveDocuments documents, LimitsConfig limits, ILogger<InplaceFiles> logger)
{
    /// <summary>How many files are put into one text, together with those inside of others.</summary>
    public const int MostFiles = 100;

    /// <param name="find">Finds the references of a text.</param>
    /// <returns>The text with the files in it, or null if looking for references takes too long.</returns>
    public async Task<MarkdownSource?> PutInAsync(MarkdownSource source, MarkdownPage page, Func<string, Task<ReferencesFound>> find)
    {
        Stitching stitching = new(resolver, limits, ReadAsync, page, find, Encoding.UTF8.GetByteCount(source.Text));
        if (!await stitching.AddAsync(source.Text, source.Parts[0].File, [page.PhysicalPath]))
            return null;
        return stitching.HasFiles ? stitching.ToSource(source.Parts[0].File) : source;
    }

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

    /// <summary>One text that is being put together.</summary>
    /// <param name="bytes">How large the text of the page's file is.</param>
    private sealed class Stitching(ReferenceResolver resolver, LimitsConfig limits, Func<string, long, Task<string?>> readAsync, MarkdownPage page,
        Func<string, Task<ReferencesFound>> find, long bytes)
    {
        private readonly StringBuilder _text = new();
        private readonly List<SourcePart> _parts = [];
        private readonly Dictionary<string, string?> _texts = new(StringComparer.Ordinal);
        private readonly Dictionary<WrittenPath, ReferenceTarget?> _targets = [];
        private long _bytes = bytes;
        private int _filesIn;
        private TimeSpan _took = TimeSpan.Zero;

        public bool HasFiles => _filesIn > 0;

        public MarkdownSource ToSource(SourceFile file)
            => new(_text.ToString(), _parts.Count > 0 ? _parts : [new SourcePart(0, file, 1, 1)]);

        /// <summary>Adds the text of a file, with what is put in place in it. False if finding that takes too long.</summary>
        /// <param name="chain">The files that are being put in, from that of the page to this one.</param>
        public async Task<bool> AddAsync(string text, SourceFile file, IReadOnlyList<string> chain)
        {
            // Line breaks at the start and the end of what is put in are left out
            bool isPutIn = chain.Count > 1;
            int from = isPutIn ? text.Length - text.TrimStart('\r', '\n').Length : 0;
            int to = isPutIn ? Math.Max(from, text.TrimEnd('\r', '\n').Length) : text.Length;

            ReferencesFound found = await find(text);
            _took += found.Took;
            if (found.TookTooLong || _took > MarkdownPreviews.MostTime)
                return false;

            List<FoundReference> wanted = [.. found.References
                .Where(reference => reference.CanBeReplaced && reference.Reference.Type == ReferenceType.Inplace
                    && reference.Start >= from && reference.End <= to)
                .OrderBy(reference => reference.Start)];
            LookUp(wanted, file);

            PartAdder adder = new(_text, _parts, text, file);
            adder.Skip(from);
            foreach (FoundReference reference in wanted)
            {
                if (reference.Start < adder.Position
                    || _targets.GetValueOrDefault(new WrittenPath(file.Directory, reference.Reference.Path)) is not { ShownFile: { } shownFile } target
                    || _filesIn >= MostFiles || chain.Count > limits.MaxInplaceDepth || chain.Contains(shownFile))
                    continue;

                int referenceBytes = Encoding.UTF8.GetByteCount(text.AsSpan(reference.Start, reference.End - reference.Start));
                long room = limits.MaxRenderedMarkdownBytes - _bytes + referenceBytes;
                bool isMarkdown = MarkdownTitles.IsMarkdown(shownFile);
                string? content = isMarkdown ? await TextOfAsync(shownFile, room) : ImageOf(target, shownFile);
                if (content is null)
                    continue;
                int contentBytes = Encoding.UTF8.GetByteCount(isMarkdown ? content.AsSpan().Trim("\r\n") : content);
                if (contentBytes > room)
                    continue;

                _filesIn++;
                _bytes += contentBytes - referenceBytes;
                adder.AddUpTo(reference.Start);
                if (!isMarkdown)
                    adder.AddInstead(content);
                else if (!await AddAsync(content, resolver.SourceFileOf(shownFile), [.. chain, shownFile]))
                    return false;
                adder.Skip(reference.End);
            }
            adder.AddUpTo(to);
            return true;
        }

        /// <summary>Finds where the references lead, as many as are looked up of one text (<see cref="MarkdownPreviews.MostPaths"/>).</summary>
        private void LookUp(IReadOnlyList<FoundReference> references, SourceFile file)
        {
            List<WrittenPath> paths = [.. references.Select(reference => new WrittenPath(file.Directory, reference.Reference.Path)).Distinct()
                .Where(path => !_targets.ContainsKey(path)).Take(MarkdownPreviews.MostPaths - _targets.Count)];
            if (paths.Count == 0)
                return;
            foreach ((WrittenPath path, ReferenceTarget? target) in resolver.Resolve(paths, page))
                _targets[path] = target;
        }

        private async Task<string?> TextOfAsync(string physicalPath, long mostBytes)
        {
            if (!_texts.TryGetValue(physicalPath, out string? text) && await readAsync(physicalPath, mostBytes) is { } read)
                _texts[physicalPath] = text = read;
            return text;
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

    /// <summary>Adds the text of one file piece by piece, and keeps where in the file it is.</summary>
    private sealed class PartAdder(StringBuilder whole, List<SourcePart> parts, string text, SourceFile file)
    {
        private int _line = 1, _lineStart;

        /// <summary>How far the text of the file was added or skipped.</summary>
        public int Position { get; private set; }

        public void AddUpTo(int end)
        {
            if (end <= Position)
                return;
            StartPart();
            _ = whole.Append(text, Position, end - Position);
            Skip(end);
        }

        /// <summary>Adds something that isn't in the file itself.</summary>
        public void AddInstead(string content)
        {
            StartPart();
            _ = whole.Append(content);
        }

        public void Skip(int end)
        {
            for (; Position < end; Position++)
            {
                bool isInsideBreak = text[Position] == '\r' && Position + 1 < text.Length && text[Position + 1] == '\n';
                if (text[Position] is not ('\r' or '\n') || isInsideBreak)
                    continue;
                _line++;
                _lineStart = Position + 1;
            }
        }

        private void StartPart() => parts.Add(new SourcePart(whole.Length, file, _line, Position - _lineStart + 1));
    }
}
