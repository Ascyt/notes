using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Notes.Features.Auth;
using Notes.Features.Components.Breadcrumb;
using Notes.Features.Components.Toolbar;
using Notes.Features.Editor;
using Notes.Features.EntrySettings;
using Notes.Features.Helpers;
using Notes.Features.HistoryViewing.Commits;
using Notes.Features.HistoryViewing.Requests;
using Notes.Features.HistoryViewing.Views;
using Notes.Features.Markdown;
using Notes.Features.Markdown.CommonMark;
using Notes.Features.Markdown.References.InEditor;
using Notes.Features.Markdown.Titles;
using Notes.Features.Media;

namespace Notes.Pages.Editor;

/// <summary>What the editor's script (FileView.ts) is told about the file.</summary>
/// <param name="CanWrite">Whether it may be changed; otherwise the editor is read-only and Save stays disabled.</param>
/// <param name="MonacoPath">Where Monaco is served from.</param>
/// <param name="ReadOnlyMessage">What the editor says when typing into it while it is read-only.</param>
/// <param name="SuggestsWords">Whether the code editor suggests words of the text while typing, which is left out for prose.</param>
/// <param name="Version">
/// The version of the text the page got (<see cref="Features.Editor.FileVersions"/>), which a save names, so that it doesn't overwrite what
/// someone else saved meanwhile.
/// </param>
/// <param name="IsTranslation">Whether it is the file as Markdown for elsewhere instead (<see cref="FileView.Translation"/>).</param>
/// <param name="References">The references in the text, which the editor colors; none in what is no Markdown.</param>
public sealed record FileEditorOptions(bool CanWrite, string Contents, string Language, string MonacoPath, string ReadOnlyMessage,
    bool SuggestsWords, uint Version, bool IsTranslation, IReadOnlyList<ColoredReference> References);

/// <summary>A file as an earlier state has it (<c>?before=</c> or <c>?commit=</c>), shown instead of the one on disk.</summary>
/// <param name="Shown">Which state it is, as the address has it.</param>
public sealed record EarlierFile(EarlierStateParameter Shown, long Size, Func<Stream> OpenContents);

public class FileView : PageModel
{
    /// <summary>The styles and scripts of the page of a file and of its binary view, by their paths in the library (see <see cref="Notes.Features.Components.Assets.ComponentAssets"/>).</summary>
    public const string Styles = "Pages/Editor/FileView.css";
    public const string Script = "Pages/Editor/FileView.js";
    public const string BinaryStyles = "Pages/Editor/BinaryView.css";
    public const string BinaryScript = "Pages/Editor/BinaryView.js";

    /// <summary>Where the file was scrolled to, so that each of its views opens there again (file-scroll-memory.ts).</summary>
    public const string ScrollMemoryScript = "Pages/Editor/file-scroll-memory.js";

    /// <summary>How far each view of the file is scrolled, as the line of its text at the top (source-scrollers.ts).</summary>
    public const string SourceScrollersScript = "Pages/Editor/source-scrollers.js";

    public string VirtualPath { get; init; } = "";
    public string PhysicalPath { get; init; } = "";

    /// <summary>Whether the user may change the contents. Without it the editor is read-only and there is no saving.</summary>
    public bool CanWrite { get; init; }

    /// <summary>The file as an earlier state has it, or null for the file on disk. Nothing of it can be changed.</summary>
    public EarlierFile? Earlier { get; init; }

    public bool ShowsEarlierState => Earlier is not null;

    /// <summary>
    /// The text of the file while it is edited live (null otherwise), which is newer than the file until it is written: what the page shows
    /// then, so that the version it saves on is the current one.
    /// </summary>
    public Func<Task<string?>>? LiveText { get; init; }

    /// <summary>Whether the file has a password of its own that is unlocked now: the toolbar has the button that locks it again.</summary>
    public bool OwnPasswordUnlocked { get; init; }

    /// <summary>
    /// Whether the file is selected now, which the box at the right of the toolbar shows and changes; null where it can't be selected (for
    /// someone not logged in, and in an earlier state), which has no box.
    /// </summary>
    public bool? IsSelected { get; init; }

    /// <summary>The query of the raw bytes of the file (of the state that is shown).</summary>
    public string RawBytesQuery => ShowsEarlierState ? "raw&" + Earlier!.Shown.QueryPart : "raw";

    /// <summary>Whether the user is an admin: the page has the way to the permissions of the file.</summary>
    public bool IsAdmin { get; init; }

    /// <summary>What the user may do with the configuration of the file; the page has the way to it if they may open it.</summary>
    public ConfigAccess ConfigAccess { get; init; }

    /// <summary>What the user may do with the keywords of the file: nothing in an earlier state.</summary>
    public KeywordsAccess KeywordsAccess { get; init; } = KeywordsAccess.None;

    /// <summary>Which of its settings have anything set, for the color of the buttons that lead there.</summary>
    public SettingsInUse SettingsInUse { get; init; } = SettingsInUse.None;

    /// <summary>
    /// For an image, video or audio file: the media before and after it in the grid of its directory (in the state that is shown), which the
    /// toolbar leads
    /// to. Null for any other file.
    /// </summary>
    public Browse.MediaNeighbours? MediaNeighbours { get; init; }

    /// <summary>Whether the page has the way to the earlier states of the file.</summary>
    public HistoryButtonState HistoryButton { get; init; } = HistoryButtonState.Hidden;

    /// <summary>
    /// In the view of a commit, the sidebar of the list of changes with what it shows from the start; otherwise null (it starts empty).
    /// </summary>
    public _CommitSidebar? CommitSidebar { get; init; }

    /// <summary>
    /// In the view of a commit, the way to what it changed of the file (<see cref="ToolbarButtons.CommitChanges"/>); otherwise null.
    /// </summary>
    public ToolbarButton? CommitChangesButton { get; init; }

    /// <summary>In an earlier state: the directories above that can't be seen as they were, for the breadcrumb.</summary>
    public IReadOnlyDictionary<string, ParentWithoutHistory> ParentsWithoutHistory { get; init; } = new Dictionary<string, ParentWithoutHistory>();

    /// <summary>Why the user can't delete the file, or null if they can.</summary>
    public string? DeleteDeniedReason { get; init; }

    /// <summary>
    /// Why the user can't add a file next to this one, or null if they may: a hint for the button that puts a file into the markdown, which
    /// may still be put elsewhere.
    /// </summary>
    public string? InsertMediaDeniedReason { get; init; }

    /// <summary>Why the user can't rename the file, or null if they can.</summary>
    public string? RenameDeniedReason { get; init; }

    /// <summary>
    /// Whether the user can't change anything about the file: not its contents, nor delete it. The page then doesn't offer the buttons that
    /// change things (save) at all, instead of showing them disabled.
    /// </summary>
    public bool IsReadOnly => !CanWrite && DeleteDeniedReason is not null;

    /// <summary>Whether the address asked for the editor (<c>?edit</c>). Only a markdown file has anything else to show.</summary>
    public bool EditRequested { get; init; }

    /// <summary>Whether the address asked for the file as Markdown for elsewhere (<c>?commonMark</c>), which wins over <c>?edit</c>.</summary>
    public bool TranslationRequested { get; init; }

    /// <summary>The largest text that is shown (<see cref="LimitsConfig.MaxTextBytes"/>).</summary>
    public int MaxTextBytes { get; init; } = new LimitsConfig().MaxTextBytes;

    public string Contents { get; private set; } = "";

    /// <summary>Why the file doesn't follow the definition of the list it is in, for whoever may change it; null where there is nothing to follow.</summary>
    public IReadOnlyList<Features.Lists.ItemProblem>? ItemProblems { get; private set; }

    /// <summary>Tells what is wrong with a text of the file as an item, for the file as it is now.</summary>
    public Func<string, IReadOnlyList<Features.Lists.ItemProblem>?>? CheckItem { get; init; }

    /// <summary>The references in the text of the editor, for their colors.</summary>
    public IReadOnlyList<ColoredReference> References { get; private set; } = [];

    /// <summary>Finds the references in a text of the file, for a page of it.</summary>
    public Func<string, MarkdownPage, Task<IReadOnlyList<ColoredReference>>>? FindReferences { get; init; }

    /// <summary>
    /// Whether the file is shown as one whose contents can't be read as text: it is binary, or text too large to be shown (<see
    /// cref="IsTooLarge"/>).
    /// </summary>
    public bool IsBinary { get; private set; }

    /// <summary>
    /// Whether the file is text, but larger than <see cref="MaxTextBytes"/>: reading it into the page would take the server's memory.
    /// </summary>
    public bool IsTooLarge { get; private set; }

    /// <summary>Whether the file is markdown, which is shown rendered unless it is being edited.</summary>
    public bool IsMarkdown => !IsBinary && HasMarkdownName;

    private bool HasMarkdownName => Path.GetExtension(VirtualPath).Equals(".md", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether there is a page of the file as Markdown for elsewhere. One that is too large has the page that says so.</summary>
    public bool CanBeTranslated => IsMarkdown || (IsTooLarge && HasMarkdownName);

    /// <summary>
    /// Whether the page shows the rendered markdown instead of the editor. That is the default for a markdown file; asking for the editor
    /// shows its source, read-only for whoever may not change it (and in an earlier state). Any other text is only ever shown in the editor.
    /// </summary>
    public bool ShowsPreview => IsMarkdown && !EditRequested && !TranslationRequested;

    /// <summary>The file as Markdown for elsewhere, shown read-only in the editor in place of its text; null unless it was asked for.</summary>
    public MarkdownTranslation? Translation { get; private set; }

    /// <summary>What the editor shows.</summary>
    public string EditorText => Translation?.Text ?? Contents;

    /// <summary>Whether the text in the editor may be changed.</summary>
    public bool CanEdit => CanWrite && Translation is null;

    /// <summary>The title of a markdown file (its first top-level heading), which the listing shows in place of its name, or null.</summary>
    public string? Title { get; private set; }

    /// <summary>The host the page is served from, which links in the rendered markdown lead to without opening a new tab.</summary>
    public string SiteHost { get; init; } = "";

    /// <summary>The full address of the site (<c>https://notes.example</c>), which the links in a translation have.</summary>
    public string SiteAddress { get; init; } = "";

    /// <summary>The rendered markdown. Only made when <see cref="ShowsPreview"/>.</summary>
    public RenderedMarkdown Preview { get; private set; } = new("", HasMath: false, HasDiagrams: false, HasAbbreviations: false);
    public long Size { get; private set; }
    /// <summary>What a binary file is shown as. <see cref="MediaKind.None"/> if the browser has nothing to show it with.</summary>
    public MediaKind Media { get; private set; }

    public string Language => TextFiles.LanguageOf(VirtualPath);

    /// <summary>Text written as prose (Markdown, plain text), where the editor's suggestions of words are more in the way than of help.</summary>
    public bool IsProse => Path.GetExtension(VirtualPath).ToLowerInvariant() is ".md" or ".txt";

    public string FormattedSize => ByteSizes.Format(Size);

    /// <param name="user">Who the page is shown to.</param>
    public async Task InitAsync(MarkdownPreviews previews, ClaimsPrincipal user)
    {
        Size = Earlier?.Size ?? new FileInfo(PhysicalPath).Length;

        bool looksBinary = await LooksBinaryAsync();
        // The file may grow after its size was looked at: what is read stops at the limit too
        byte[]? bytes = looksBinary || Size > MaxTextBytes ? null : await ReadAtMostAsync();
        if (bytes is null)
        {
            IsBinary = true;
            IsTooLarge = !looksBinary;
            Media = MediaTypes.KindOf(PhysicalPath);
            return;
        }

        using (StreamReader reader = new(new MemoryStream(bytes), detectEncodingFromByteOrderMarks: true))
            Contents = await reader.ReadToEndAsync();
        if (Earlier is null && LiveText is not null && await LiveText() is { } live)
            Contents = live;
        if (IsMarkdown && CanWrite && !TranslationRequested)
            ItemProblems = CheckItem?.Invoke(Contents);
        MarkdownPage page = new(PhysicalPath, user, SiteHost, RawBytesQuery, ShowsEarlierState);
        if (IsMarkdown)
            Title = await previews.TitleOfAsync(Contents, page);
        if (ShowsPreview)
            Preview = await previews.RenderAsync(Contents, page);
        else if (IsMarkdown && TranslationRequested)
            Translation = await previews.TranslateAsync(Contents, page, SiteAddress);
        else if (IsMarkdown && FindReferences is not null)
            References = await FindReferences(Contents, page);
    }

    /// <summary>The contents of the file that is shown: as the earlier state has it, or on disk (which a save may replace meanwhile).</summary>
    private Stream OpenContents()
        => Earlier?.OpenContents() ?? new FileStream(PhysicalPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private async Task<bool> LooksBinaryAsync()
    {
        await using Stream stream = OpenContents();
        return await TextFiles.LooksBinaryAsync(stream);
    }

    private async Task<byte[]?> ReadAtMostAsync()
    {
        await using Stream stream = OpenContents();
        return await TextFiles.ReadAtMostAsync(stream, MaxTextBytes);
    }
}
