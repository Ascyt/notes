# Components

How the parts of the pages are built, so that each part can be swapped by a site (how a site does that is in [Using the app in a site](../library.md#changing-a-component)).

A component is a part of a page that has its own folder, with what it is made of kept apart:

| Part | File | What it is |
|---|---|---|
| HTML | `_Name.cshtml` and its model `_Name.cshtml.cs` | The skeleton. It holds no text a user reads and no style. |
| Texts | `NameTexts.cs` | Every text of the component that isn't made by a user: labels, tooltips, messages, what the server answers. A class with a virtual member for each text. |
| Styles | `_Name.scss` | The styles (SCSS), in a file of their own, never in a `<style>` of the view. Built into `_Name.css`. |
| Script | `_Name.ts` | The script (TypeScript), next to the view, never inline (see [Principles](principles.md)). Built into `_Name.js`. |

Features that are no part of a page (an action, a service) keep their texts class in their folder too (`UploadTexts` for the upload, with its `UploadHandler`). The pages themselves are components of the same kind: `Pages/Browse` has `DirectoryView.cshtml`, `DirectoryView.scss` and `ListingTexts.cs`, and its parts one folder deeper (`EntryTable`, `MediaGrid`).

## Texts

A texts class is not sealed and has no state. A text without parts is a virtual property, one with parts a virtual method, whose parameters are what is put in (a name, a count, whether it is about a file or a directory):

```csharp
public class RenameTexts
{
    public virtual string Rename => "Rename";
    public virtual string Renamed => "Renamed to {name}.";
}

public class ToolbarTexts
{
    public virtual string Download(bool isFile) => isFile ? "Download this file" : "Download this directory as a zip";
}
```

- The default is English, written in the neutral wording of the [principles](principles.md). A site overrides what it says differently.
- A text that says what a user did wrong, or what happened, does not name the things of this app that are no part of what the user sees.
- Each class is registered by its feature with `TryAddSingleton`, so a class of a site that is registered before or after takes its place. Add a class to the feature's registration (`AddComponents`, `AddEditor`, `NotesHosting.cs` for the shared ones).
- Views and handlers get it by injection (`@inject ToolbarTexts Texts`, a constructor parameter), never by `new`. Where nothing can be injected (a value parsed in a static method) there is `ConfigTexts.Default`; use it as the last resort.
- Text that the server says in a response (a refusal, a message of a save) is in a texts class too, so a site's wording reaches it. Only what no user of the app ever sees stays in code: log lines, exceptions for a mistake in the code or in the settings, the text of a kill switch marker.
- Tests don't check a text's wording ([principle 27](principles.md#27-tests-check-logic-not-wording-or-looks)). A test that needs one takes it from the class.

### Texts in scripts

A script gets its texts from the same class. The view writes them into a block, and the script reads them:

```cshtml
<script-texts id="upload-texts" texts="@Texts"/>
<script component-asset="Features/Components/Upload/_Upload.js"></script>
```

```js
const texts = textsOf('upload-texts');
notify(fillIn(texts.uploaded, { count: 3 }));    // "Uploaded {count} files."
```

Every public string property of the class is in the block, by its name in camelCase, so a property is all it takes to make a text reach the script. A text with parts is a property with the parts in braces (`{count}`), which `fillIn` puts in (both are in `site.ts`); methods are not in the block. The block is on the page for everyone who sees it, so a text only the server shows, and only to some users (to admins, say), is marked `[NotForScripts]` and left out. Give `texts` an array to pass several classes. The block is JSON in a `<script type="application/json">`, which the browser doesn't run, so the site's policy needs no exception for it.

## Styles and scripts

The styles and scripts of the components are written in SCSS (`_Name.scss`) and TypeScript (`_Name.ts`), and stay next to their views. The build of `Notes.csproj` makes the `_Name.css` and `_Name.js` beside them (`npm run build` in `src/Notes`), which git doesn't keep: only the sources are in the repository. `Notes.csproj` serves the built files as static assets of the library (at `/_content/Notes/` and the path of the file, with a fingerprint in the address and compressed), so `wwwroot` only holds the libraries (`wwwroot/lib`, LibMan). The `ComponentAsset` items there name which files: everything under `Features/` and `Pages/` that ends in `.css` or `.js`. Their names don't end in `.cshtml.css`, which would make them [scoped CSS](https://learn.microsoft.com/aspnet/core/razor-pages/ui-class) of the view: that is bundled and can't be replaced. A site replaces the built file (by its `.css` or `.js` path, see below), whatever it is written in itself.

### Building them

The packages that do it (`sass`, `typescript` and `esbuild`), and those of CodeMirror, are in `src/Notes/package.json`, and `Notes.csproj` runs the build before the files are served: `npm ci` when `package-lock.json` is newer than what is installed, then `npm run build` when a source changed. So `dotnet build` is all it takes, with Node and npm on the machine (and in the build stage of the Dockerfile). A mistake in a stylesheet or a type error in a script fails the build.

### SCSS

`build-styles.mjs` compiles every `.scss` under `Features/` and `Pages/` to the `.css` next to it, one by one (Sass's own directory mode would take the files that start with an underscore for partials). What several of them share is in `src/Notes/Styles/`, which is only imported (`@use 'layers';`) and not compiled itself:

- `_layers.scss`: the `z-index` of what sits over the page, in one place, so that it is clear what covers what.
- `_mixins.scss`: the breakpoints and the parts that are the same in several components (the frame of an editor, the thin progress bars, the `hidden` attribute that wins over a `display`).

### TypeScript

`tsc` (`tsconfig.json`, strict) turns every `.ts` under `Features/` and `Pages/` into the `.js` next to it, without bundling (esbuild is only for a library, see below). The scripts are plain scripts and no modules (no `import` or `export`): a page loads them one by one with `<script>`, and a site replaces one alone. So:

- What a script offers the others is a property of `window` (`window.notify = …`), which the others use as `notify(…)`. Each is declared once, with its type, in `Typings/globals.d.ts`, so that both ways of writing it are checked. A script that offers something adds it there.
- CodeMirror, which the simple editor is made with, only comes as modules. `build-bundles.mjs` makes one script of them with esbuild (`Features/Editor/Simple/codemirror.js`, with the licenses at its end), which puts what `codemirror.bundle.mjs` lists on `window.CodeMirror`. What a script starts to use of it is added there and in `Typings/codemirror.d.ts`, which takes the types from the packages.
- Monaco, Bootstrap, KaTeX and Mermaid are loaded by the pages and not built here. `Typings/monaco.d.ts` and the end of `globals.d.ts` declare the part of them that the scripts use, by hand (what a script starts to use is added), so that no package is needed for them.
- The top-level names of all scripts share one scope, as they do in the browser: a script keeps its own in a function that it runs at once, and what it offers goes on `window`.

A component names its files by their path in the library, as a constant next to the component, which a site uses to replace one:

```csharp
public class _Toolbar : PageModel
{
    public const string Styles = "Features/Components/Toolbar/_Toolbar.css";
}
```

Linking them:

- `<component-styles/>`, in the head of every layout (`_Head.cshtml`), links the styles of all components, and then those the site added (so the site's win where they set the same). A feature adds its stylesheets with `services.AddComponentStyles(_Toolbar.Styles, …)`.
- `<component-style path="…"/>` in a view links a stylesheet that only that page needs (how a Markdown file is printed). It lands in the head with the others: a page is made before its layout, so the tag helper hands the path to `<component-styles/>`.
- `<script component-asset="…">` and `<link rel="stylesheet" component-asset="…"/>` link a script or style by its path. The address comes from `ComponentAssets`, with the fingerprint, and the tag is left out where the site replaced the file with nothing.

All of that is in `Features/Components/Assets` (`ComponentAssets`, `ComponentAssetTagHelpers`, `ScriptTextsTagHelper`).

### The groups of the toolbar

Each button of `ToolbarButtons` has a `ToolbarGroup`: what it is about (editing, options, history, the entry as a whole, …). The page decides the order of the buttons; the toolbar draws a faint line wherever two buttons next to each other are of different groups. A group whose buttons are all hidden by a script gets no line, as the style draws them (`_Toolbar.scss`). A toolbar too long for a phone goes on in a second row.

## Tag helpers and partials for what the components share

Markup that several components have the same is written once. What is a few attributes around a fixed structure is a tag helper (in a folder of `Features/Components`, found by `@addTagHelper *, Notes` of the `_ViewImports`); a block of markup with a model of its own is a partial, like every component. A tag helper holds no text: the view gives it the texts from its component's texts class, so a site's wording still reaches it.

| Tag | What it makes |
|---|---|
| `<modal id title close-label>` and `<modal-footer cancel-label>` | A dialog: its frame and header (the title, the X where there is a `close-label`), and the footer with the button that cancels. Inside is the body, written by the view as `<div class="modal-body">` (or a `<form class="modal-body">`). `scrollable`, `large`, `static-backdrop` (left by its buttons only) and `above-busy-overlay` are Bootstrap's and the page's options for it; `form-id` makes the whole dialog a form, and `form-page` one that posts to a page (with the antiforgery token). The body of a `scrollable` one gets the focus when it opens (`site.ts`), so that the arrow keys scroll it, unless its script focuses a field. Other attributes (`data-…`) go on the dialog. Its title is labelled by `{id}-title`. |
| `<button-icon icon small>` | The icon of a button and the spinner that takes its place while it works (`setButtonBusy`, `site.ts`). Without `icon`, what is inside is what the spinner replaces. A button without this tag gets the spinner before its text. |
| `<button action-label disabled-reason icon-only>` (also `<a>`) | What `site.ts` needs of a button that can say why it can't be used: its label, the reason, and `aria-disabled`. A click on it says the reason in a toast. So does one on anything else that is `disabled`, where it or what is around it (its `<label>`, its row) has the reason in `data-disabled-reason`. |
| `<progress-bar label percent striped inline>` | A progress bar. The script moves it; `percent` is where it starts. `inline` makes it of spans, to stand in a line of text. |
| `<password-field id toggle-id label show-label>` | A password field with the button that shows it. |
| `_UploadProgress` (a partial) | The spinner, status line and bar of a dialog that sends files: the upload's and that of the media of a file. |

A new dialog is `<modal>` and `<modal-footer>`, not the Bootstrap markup again.

## Cards of entries

Any link to an entry gets the [card](../usage/references.md#the-card) with `data-card="true"`, on every page and also when it comes in later (`reference-cards.ts` listens on the document). Whether the entry has one, `EntryCards` says, by its kind, its `showInCard` and whether it is zipped; it is to be asked for an entry that the user may open. The links of a Markdown file get it while the file is rendered (`MarkdownPreviews`, for who reads it).

What isn't a link that is pointed at (the runner's chosen result) shows a card with `entryCards.showBeside(link, box)`. There is one card at a time, and one request at a time: while one is on its way, only the entry that is pointed at when it is answered is asked for next, so moving over a hundred names asks for a few of them. A request that takes longer than a quarter of a second is given up on for the next one.

The styles are among those of every page, the scripts come with `_Scripts.cshtml` (`_MarkdownScripts.cshtml`, which a page that needs them earlier, such as that of a Markdown file, has further up; they are only put in once).

## Fragments

A fragment is a part of a page that the browser fetches on its own, as HTML: a dialog once it is opened, or an extra the page doesn't wait for ([principle 15](principles.md#15-the-server-renders-the-html)). It is asked for at the address of the page, `?fragment={name}` (`src/Notes/Features/Fragments`), and answered with a partial view and its model, without the layout and never from a cache. There are two kinds, both registered with `AddFragment<…>()`:

| Kind | Answered | For |
|---|---|---|
| `IAppFragment` | At any address, before its entry is looked at (`AppFragmentFilter`), also where that is locked or doesn't exist. So it must tell nothing of the entry. | What is the same on every page: the open tabs, the operations, the password, the peek, the kill switch, the JSON descriptions |
| `IEntryFragment` | Like an action of the entry (`FragmentHandler`), for who may read it | What is about the entry: uploading, its history, downloading an archive |

Each says itself who gets it (`ViewFor`, or `ViewForAsync` for one that has to wait for something, gives null for everyone else), and is answered with 404 otherwise, like one that doesn't exist. Hiding the button is not enough.

An action of its own can answer with HTML in the same way (`FragmentAnswers`), where it has a query rather than a name: the results of the runner (`?runner=`, `_RunnerResults`).

### Dialogs

No dialog is in the page from the start. It is fetched when it is opened, and gone again once it is closed (`Features/Components/Modal/dialogs.ts`):

- `openDialog(name, { button, query, prepare })` fetches and shows it. The `button` shows a spinner meanwhile; without one, a card at the bottom says that it loads. `prepare` gets the dialog before it is shown: the script looks up its elements there, not when the page loads.
- A dialog without a script of its own opens by an attribute: `<button data-open-dialog="kill-switch">`.
- A dialog that a page shows at once comes with the page, in a `<template data-dialog="…">` (the password, on the page of a locked entry).
- If it can't be fetched, a message says so.

### Extras

An extra is loaded by HTMX once the page is there: an element with `hx-get="?fragment=…"` and `hx-trigger="load"`, which holds the partial `_LoadingExtra` (a small gray spinner, and what is loading) until then. The page leaves it out where the server already knows that there is nothing to show. `_RecentlyOpened` is the example. One that changes is fetched again when its script triggers `notes:refresh`.

What is folded in is loaded the same way, but once it is opened: the element is in the `<details>`, with `hx-trigger="toggle from:closest details"` and `hx-swap="outerHTML"`, so that what was fetched takes its place and isn't fetched again. `_DocumentedProperties` is the example. If something can't be fetched, `_LoadingExtra` says so in place of the spinner (`site.ts`), and opening it again tries again.

HTMX comes through LibMan (`src/Notes/libman.json`), as the other libraries do: after a change of that file, `libman restore` is run in `src/Notes`.

## The peek

Shift and a click (or a long tap) on a link with `data-peek` opens its page in a dialog, the peek (`src/Notes/Features/Peek`, [for users](../usage/browsing.md#peek)). The page in it is the usual one in an `<iframe>`, not a fragment: a page has scripts, shortcuts and a live connection, which count on being the only ones.

- **Which links:** `data-peek="hold"` opens by both ways, `"click"` only by Shift and a click (the picture of a media tile, as holding it selects). A button of the toolbar has it through `ToolbarButton.HasPeek`. The links of a rendered file to other entries need no attribute. A script opens one with `openPeek(link)`.
- **The page in it** knows that it is in a peek (`window.isInPeek`, and the class `in-peek` on `<html>`). What is marked `data-outside-peek` (the header and the footer) and the breadcrumb are hidden. Another peek opened in it takes its place. The messages of the page behind are under the peek (`_layers.scss`).
- **Keys** are those of the page in it, also while the focus is on the frame of the dialog, which hands them on. Escape closes the peek where it did nothing in the page. Holding Right Ctrl shows the shortcuts of the dialog with those of the page: that of the × only where Escape would close the peek.
- **From the editor of a Markdown file**, the Preview button shows the file with what isn't saved (`markdown-unsaved.ts`): the editor has its text rendered by the server (`POST ?render`), and the page in the peek puts it in place of the saved one and isn't updated live. With auto-save the server has the text already.
- **The same file edited in both:** the editor in the peek starts with the draft of the one behind it. If it leaves another text, the page behind is loaded again and goes on with that one, rather than overwriting it with its older one.
- **The focus** goes back to where it was, so typing in an editor goes on at the cursor.
- **Closing it** asks first if the page in it has unsaved changes. If the page in it sent something (any request but a `GET`), the page behind is loaded again, unless it has unsaved changes itself.
- It has its own id as a tab, so it is listed in the open tabs like any other page.

## Adding a component

1. A folder `Features/Components/Name/` (a part of a page of one feature can live in that feature's folder, as `Pages/Browse/EntryTable`).
2. `_Name.cshtml` and `_Name.cshtml.cs`, a typed model for the view with a `public const string Styles`/`Script` for its files. The view is used with `<partial name="_Name" model="…"/>` and gets its texts with `@inject NameTexts Texts`.
3. `NameTexts.cs` with a virtual member for each text, and the registration `TryAddSingleton<NameTexts>()` in the feature's `Add…` method.
4. `_Name.scss` and `_Name.ts` if it needs them, and their constants (which name the built `_Name.css` and `_Name.js`, as those are what is served). Styles used by every page are registered with `AddComponentStyles`; a script is linked by the view with `component-asset`. Nothing inline.
5. Replacing it by a site needs nothing more: the view is replaced by a view at the same path, the texts by a class, the styles and scripts by `Replace`.
6. A test in `ComponentAssetTests` if it has something the others don't have.

## Layout and pages of the app

The layout is made of components too (`Pages/Shared/AppLayout`: `_Head`, `_Overlays`, `_Scripts`, `_MenuItems`, `_AccountMenu` (or `_AccountButtons` and `_AccountUser` apart), `_ThemeToggle`) with `LayoutTexts`, and the pages of the app under `/_/` have `AppPageTexts`, `AuthTexts` and `KillSwitchTexts`. Which classes hold which texts:

| Class | What it holds |
|---|---|
| `ToolbarTexts`, `BreadcrumbTexts`, `ToastTexts` | The toolbar's tooltips, the breadcrumb, the stack of messages |
| `ListingTexts` | The directory listing (headings, empty states, the media grid) |
| `CreateTexts`, `RenameTexts`, `SelectionTexts`, `UploadTexts`, `TransferTexts`, `ArchiveTexts` | The components of those names (the archive's is the dialog that asks how to make one), and what their handlers answer |
| `BusyTexts` | What covers the page while something long runs (`_BusyOverlay`, see `whileBusy` in `site.ts`) |
| `EditorTexts`, `EditorToolbarTexts`, `EditorHelpTexts`, `InsertMediaTexts`, `MarkdownTexts`, `MediaTexts` | The editors with their toolbar and help, and the dialog that puts a file into a Markdown file, the preview, what is shown of media |
| `InformationTexts` | The dialog with what there is to know about an entry |
| `HistoryTexts` | The history views, and the description of a commit |
| `ConfigEditorTexts`, `ConfigTexts` | The configuration editor, and what is said about a configuration (errors, the meaning of each setting) |
| `ListTexts`, `ListDefinitionViewTexts`, `DefinitionChangesTexts` | What is said about the definition of a list (errors, the meaning of each property) and about items that don't follow it, the page that edits it, the dialog that asks whether the items should follow a change |
| `EntryTexts`, `NameTexts` | What any action about an entry answers (not found, refused); why a name can't be used |
| `RunnerTexts` | The runner (the field that goes to an entry by name) |
| `DocumentedPropertiesTexts` | What is around the JSON description, below the editors for JSON (`_DocumentedProperties`; see [principle 21](principles.md#21-what-can-be-written-is-said-where-it-is-written)) |
| `DialogTexts`, `LoadingTexts`, `PeekTexts` | What is said while a dialog or an extra loads (or that it can't be), the peek |
| `LayoutTexts`, `AppPageTexts`, `AuthTexts`, `KillSwitchTexts` | The layout, the pages of the app, the login, the page of a shut down app |

Texts are for the interface only. The names of things in the code stay English and generic (`App`, `Entry`).
