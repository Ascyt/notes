# Viewing and editing files

What a file shows depends on its kind.

## Markdown

A Markdown file (`.md`) opens rendered: headings, lists, tables, task lists, code blocks, quotes, links, images and footnotes. HTML written into a file is shown as text, never run. A line break in the text is a line break in the rendered view. A blank line between list items starts a new group of items, a small gap below the one before, instead of spreading the whole list out.

Besides what Markdown always has:

| Written as | Shows |
|---|---|
| `~~text~~`, `==text==`, `++text++` | Text that is struck through, highlighted or underlined |
| `H~2~O`, `x^2^` | Subscript and superscript |
| `. ` at the start of a line | An item of a numbered list that [counts by itself](writing-markdown.md#numbers-that-count-themselves) |
| `a. `, `A. `, `i. `, `I. ` at the start of a line | A list with letters or Roman numerals |
| A word on a line, `: What it is` on the next | A definition list |
| `:joy:` | An emoji, by its name |
| ` ```csharp ` … ` ``` ` | Code, highlighted for its language (most common languages; others stay plain) |
| `$a^2$`, and `$$` on the lines before and after a formula | Math in LaTeX, inline or as a block of its own |
| ` ```mermaid ` … ` ``` ` | A [mermaid](https://mermaid.js.org) diagram |
| `> [!NOTE]` (also `TIP`, `IMPORTANT`, `WARNING`, `CAUTION`) at the start of a quote | An alert, colored by its kind |
| `:::warning` … `:::` | A box around what is in it; `note`, `info`, `tip`, `important`, `warning`, `caution` and `danger` are colored |
| `phone:: 123` at the start of a line | A [field](fields.md): a value with a name |
| `^^^` before an image, `^^^ Caption` after it | The image with a caption |
| `![Name](clip.mp4)`, `![Name](song.mp3)`: an image that is a video or audio file | The browser's player for it |
| `^^ Text` | A footer, in small print |
| `""Title""` | A citation |
| `*[W3C]: World Wide Web Consortium` on a line of its own | Every "W3C" in the file marked as an abbreviation; hovering, tapping or focusing it shows what it stands for |

A file can also mention other entries by a keyword (`@johndoe`) or their path (`./prices.md`), show what is in them in a card, or put them in place (`./prices.md:inplace`): see [References in files](references.md).

Not all of this is known elsewhere. The Markdown icon (or `m`) shows the file as Markdown that other apps understand, to be copied: see [Markdown for elsewhere](commonmark.md).

### Sections

Every heading starts a section, which has a name: `my-title` for "## My title". The name is made from the text of the heading, so it changes with it. One that stays is set after the heading, and isn't shown:

```markdown
## My title {#prices}
```

- **Opening it:** `#prices` at the end of the address of the file opens it at that section, as does a link to it: `[the prices](#prices)` in the same file, `[the prices](./shop.md#prices)` in another. An address with a section wins over where the file was scrolled to; going back to a page does not.
- **The link icon** after a heading, shown while the heading is pointed at, tapped or focused, puts the section into the address bar, to be copied from there. Every heading has it, with a name of its own or without.
- **What belongs to it:** everything below the heading, up to the next one of the same or a higher level.
- **Two with the same name:** the name leads to the first one. The others get a number (`prices-1`).
- A name of its own has at least two characters, without spaces. In a name made from the text, letters that aren't Latin are left out; where nothing remains it is `section`.

A [field](fields.md#a-field-on-its-own) is a section too, by its name. A section can also be [put in place](references.md#in-place) in another file.

### Links and large files

A link to another site opens in a new tab; a link to the entries stays in the same one.

A file that can't be rendered (very large, nested very deeply, or taking too long) is shown as its source instead, with the reason above it.

| Desktop, light | Phone, dark |
|---|---|
| ![A rendered Markdown file](../screenshots/markdown-preview-desktop.png) | ![A rendered Markdown file on a phone](../screenshots/markdown-preview-phone.png) |

The pencil icon (or `e`) opens the editor, the book icon (or `e` again) goes back to the rendered view, at the part of the text the editor was scrolled to (and the editor opens where the rendered view was). Without permission to change the file, and in an earlier state of the entries (`?before=`, `?commit=`), the code icon (also `e`) takes the place of the pencil: it opens the source in the editor, read-only.

While it is open, the rendered view follows the file: what is written in another tab or by someone else (with auto-save, at most every half second) and every save shows up in it, without loading the page again. Only the parts that changed are replaced. This needs to be logged in; an earlier state of the entries doesn't change.

The PDF icon (or Ctrl+P) saves the rendered file as a PDF: it opens the browser's print dialog, where "Save as PDF" is chosen as the printer. The PDF has only the text, without the page around it, always in the light theme, with the name of the file and the date at the top of every page and the page number at the bottom; the browser suggests the name of the file as the name of the PDF. Browsers that can't replace their own header and footer with these (Firefox, for instance) print theirs at the edge of the paper instead; a message then says that unchecking "Print headers and footers" in the print dialog gives the best result. Math and diagrams are in it as they are shown, and its text can be selected and searched.

Pointing anywhere on the line of a part of the rendered text (a paragraph, a list item, a heading, a code block, …), tapping it, or moving the focus into it shows a small pencil to its left. It opens the editor with the cursor where that part is written, scrolled to the middle of the editor. Where the file can't be changed it is the code icon, and the editor is read-only.

On a narrow screen, such as a phone, there is no room left of the text: tapping a part of it shows the pencil over the text, right above where it was tapped, and the editor opens with the cursor at that very character. Tapping the same part again, or anywhere else, takes it away. Tapping a [reference](references.md) shows its card instead.

Holding Alt shows the pencil right where the mouse is, as long as it is over text; clicking then opens the editor with the cursor at that character. With Shift, a click on the pencil, or on the text while Alt is held too, opens the editor at that place in a [peek](browsing.md#peek) instead; so does holding a finger on the pencil. The character is found again in the text by the rendered words before it, so behind markup that shows something other than what is written (math, emoji) it may be a little off.

## The editors

Every text file can be edited in the browser. There are two editors; the choice between them is the option `editor` (see [The options](../preferences/options.md)), the simple editor on phones unless something sets otherwise, and switching keeps the choice in the browser:

- The **code editor** (Monaco, the editor of Visual Studio Code), with highlighting, search and everything else of a code editor.
- The **simple editor**, only the text, which works better on phones. Nothing in it is highlighted but [references](references.md#in-the-editors). In a long file, the browser's own search only finds what is near the part that is shown; the code editor searches all of it (Ctrl+F).

| Code editor | Simple editor, on a phone |
|---|---|
| ![The code editor](../screenshots/editor-desktop.png) | ![The simple editor on a phone](../screenshots/simple-editor-phone.png) |

Above the editor is a row of icons of its own, the [editor toolbar](writing-markdown.md#the-editor-toolbar): for a Markdown file, buttons for bold text, lists, links and other markup, and for every text file those named here. The phone icon in it switches to the simple editor, the keyboard icon back to the code editor. In the simple editor, as a phone has no Tab key, the two indent icons (or Ctrl+] and Ctrl+[) do what Tab and Shift+Tab do in the code editor: indent the selected lines, or put an indent at the cursor, and take an indent away again; the editor keeps the focus, and with it the keyboard of a phone. In Markdown and plain text files (`.md`, `.txt`) the code editor doesn't suggest words while typing. In a Markdown file, Enter in a list goes on with it: the next line gets the same bullet and indent, the next number (the items after it [count on](writing-markdown.md#written-numbers)), or an empty task box; Enter on an empty item takes its bullet away instead (its indent stays), and Shift+Enter is a plain line break. Tab on a list item indents the whole item, wherever the cursor is in it, and Shift+Tab takes it back, in both editors (in the simple editor, Tab elsewhere moves the focus on, as in any text field); the indent icons do the same with a list item. On a phone, the editor ends above the open keyboard, so the breadcrumb and both toolbars stay in sight while typing at its bottom. The floppy disk icon (or Ctrl+S) saves; it is only blue while there is something to save. Leaving the page with unsaved changes asks first.

In a Markdown file, the image icon of the editor toolbar (or Alt+I) puts an image, a video or any other file into the Markdown file. A dialog asks for the file and where it is saved: `./assets/` next to the Markdown file and the file's own name, unless another path is written there (relative to the Markdown file, `../` to go up, or from the root with `/`). Directories that aren't there are created. **Show file in-place**, which is on at first, decides whether the file itself is shown in the rendered view, or only a link to it. Uploading writes one of these where the cursor is:

| File | In place | Not in place |
|---|---|---|
| An image, video or audio file | `![Name](./assets/photo.jpg)` | `[Name](./assets/photo.jpg)` |
| A Markdown file | `[Name](./assets/text.md:inplace)`, which shows [its text](references.md#in-place) | `[Name](./assets/text.md)` |
| Anything else | Can't be shown, so the switch is disabled | `[Name](./assets/file.zip)` |

A name that is taken gets a number, as with any upload. Pasting an image (a screenshot, for instance) or dropping files into either editor opens the same dialog with the file already chosen; a dropped file is linked where it was dropped, and a pasted image is named after the date and time, as new files are. What is pasted together with text (cells of a spreadsheet, for instance) is pasted as the text.

In the code editor, Ctrl+G goes to a line: `42`, `42:7` (with the column), or `+5` and `-5` for five lines below or above the cursor; while the field starts with `+` or `-`, the line numbers count from the cursor's line. Alt+Left and the mouse's back button go back to where the cursor was before it jumped (by a click, Ctrl+G, a search), Alt+Right and the forward button forward again.

A file opens where it was scrolled to the last time it was left (unless its address names a [section](#sections)), as it is kept in the browser: the rendered view, the code editor and the simple editor share it, kept as the line of the text at the top, so each of them opens at the same part of the text whichever was scrolled last. Switching between the two editors keeps it too. Reloading the page starts at the top again.

The magnifying glass icons of the editor toolbar (or Alt+Plus and Alt+Minus) make the text of the editor larger and smaller; inside the editor, Ctrl+Plus, Ctrl+Minus and Ctrl+scrolling do the same, and Ctrl+0 goes back to the usual size. Both editors share the zoom, and it is kept in the browser, as a local preference (the option `zoom`, see [The options](../preferences/options.md)).

A file that may be read but not changed opens in the editor as read-only, and the Save icon says why it can't be used.

## Images, video, audio and PDF

Images, videos, audio files and PDFs are shown on the file's page by the browser. On these, the code icon shows the file on its own, as the browser would (`?raw`). On an image, video or PDF, the expand icon (or `f`) shows it over the whole screen; Escape (or `f` again) leaves it. Other files can't be viewed like this, and say so: an HTML or SVG file sent as what it is could run scripts as a page of the site.

On an image, video or audio file, the two arrow icons at the left of the toolbar (or the arrow keys left and right) go to the media before and after it, in the order of the grid of its directory (see [Browsing](browsing.md#directories)). They are gray at the first and the last. Media that can't be opened are skipped; in an earlier state, they go through the media as they were then.

Images that browsers can't show themselves are converted for showing: photos of phones (HEIC/HEIF) and cameras (RAW files such as CR2, NEF, ARW or DNG), JPEG XL, JPEG 2000, TIFF, Photoshop and GIMP files, and many older formats. They are shown as JPEG, or as PNG where they are transparent; only the first page or layer is shown (the merged image of a Photoshop file). Downloading them still gives the file as it is. A file that isn't the image its name says can't be shown. The small pictures of the grid of a directory (`?thumbnail`) are made the same way, of every kind of image: at most 320 pixels on the longer side, as WebP.

![An image](../screenshots/image-desktop.png)

Other files that aren't text can't be shown, and only be downloaded.

## Downloading

The download icon (or Alt+PageDown) downloads the file. For a directory it downloads an archive of everything in it that may be read, and so does the selection's Download for more than one entry (see [Selecting](organizing.md#selecting-copying-and-moving)). A dialog asks how to make it first:

- **Format:** `.7z` (the default), which is smaller, or `.zip`, which every system opens without another program.
- **Compression:** None (store) for a zip or Min for a 7z, then Medium, High or Max. The higher, the smaller the archive and the longer it takes to make.
- **Password:** optional. With one, the archive is encrypted (AES-256); a 7z hides the names of the files inside too, a zip can't.
- **What it says about its directories:** a box for each kind of file that is in it, ticked at first: **Keywords** (`.keywords.json`), **Definitions of lists** (`.listdef.json`), **Configurations** (`.config.json`) and **Permissions** (`.perms.json`). Ticked, they go into the archive, so that they can be [uploaded with it](organizing.md#what-an-archive-says-about-its-directories) again. There is no box for a kind that isn't in it. In directories that are zipped now it isn't known what there is, so where one of them is unzipped for the download, all boxes are there.

What goes in is what you may see: the keywords and the configuration of the directories whose keywords and configuration you may open, as their pages show them to you (without the entries of files you can't see, and with `(hidden)` in place of the hash of a password you may not change), and the permissions for admins only. Everything else is left out; the dialog says so in general, to everyone but admins, whether there is any or not.

The format and compression start as the option `downloadArchive` sets them (see [The options](../preferences/options.md)); what is chosen is kept in this browser as a local preference for the next time, the password never is. The archive is made on the server while the page is covered, with a bar that shows how far it got (the page can't be left meanwhile; closing it anyway cancels the archive after a minute), and then downloaded; entries without read access are left out, and a message says so. It is kept on the server for an hour, then deleted.

Without logging in, and in an earlier state, a directory is downloaded as a zip right away, without the dialog; of the files above, it has the definitions of lists only (for admins, all of them).
