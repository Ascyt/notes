# Writing Markdown

What the [editors](viewing-and-editing.md#the-editors) do to make writing Markdown easier: buttons and shortcuts for its markup, boxes that Tab leaves, lists that go on by themselves, and sections that fold.

## The editor toolbar

Directly above the editor of every text file, below the line under the toolbar of the page, is a second row of icons: the *editor toolbar*. The toolbar of the page is about the file (saving, downloading, its history), the editor toolbar about writing in it. It is one line, which scrolls sideways where the icons don't fit, such as on a phone, and it stays in sight while the text scrolls.

It has two parts, with a line between them. The first is only there for a Markdown file that may be changed:

| Button | Writes | Shortcut |
|---|---|---|
| Bold | `**text**` | Ctrl+B |
| Italic | `*text*` | Ctrl+I |
| Underline | `++text++` | Ctrl+Shift+U |
| Strikethrough | `~~text~~` | Ctrl+Shift+X |
| Highlight | `==text==` | Alt+Shift+H |
| Code | `` `text` `` | Ctrl+E |
| Heading (a menu of the six levels) | `# ` to `###### ` | Ctrl+Shift+1 to Ctrl+Shift+6, [Ctrl+Shift+H](#the-menus) for the menu |
| Numbered list | `. ` | Ctrl+Shift+7 |
| Bullet list | `- ` | Ctrl+Shift+8 |
| Task list | `- [ ] ` | Ctrl+Shift+9 |
| Quote | `> ` | Alt+Q |
| Code block | ` ``` ` on the lines before and after | Ctrl+Shift+E |
| Link | `[text](address)` | Ctrl+K |
| Image or another file | See [Images and other files](viewing-and-editing.md#the-editors) | Alt+I |
| Insert (a menu) | A table, a line, an alert, a box, math, a diagram, a footnote, a caption, an abbreviation, subscript, superscript, a [field, a longer field](fields.md), a file in place | [Alt+Shift+I](#the-menus) |

The second is there for every text file:

| Button | Does | Shortcut |
|---|---|---|
| Indent, outdent (simple editor only) | As Tab and Shift+Tab | Ctrl+], Ctrl+[ |
| Zoom out, zoom in | The size of the text | Alt+Minus, Alt+Plus |
| Simple editor or code editor | Switches between the two | Alt+Shift+E |
| Fold or unfold all (code editor only) | See [Folding](#folding) | Alt+. |
| Help (a question mark in a circle) | Opens [the help of the editor](#the-help-of-the-editor) | Ctrl+F1 |

In a Markdown file, Ctrl+I and Ctrl+K take the place of what they do in the code editor otherwise: Ctrl+Space still shows suggestions, and the shortcuts of two steps that start with Ctrl+K are gone.

### The menus

Both menus can be used without a mouse. Their shortcuts open them with the focus in them: Tab and the arrow keys go through what is in them, Enter chooses, Escape goes back to the text. Holding the right Ctrl key while one is open shows the shortcuts of what is in it.

- **Alt+Shift+I** opens the Insert menu at its first item.
- **Ctrl+Shift+H** makes a heading an ordinary line again. Anywhere else, it opens the heading menu at the level of the heading above the cursor, or at the first level if there is none.

While the focus is in the editor or its toolbar, Ctrl+Shift+H is always this one. Elsewhere on the page it leads admins to Hangfire.

### On and off

The buttons of markup are switches. While the cursor is in bold text, the bold button is green, whoever wrote the text and however (`__text__` is bold too); in bold text within italic text, both are.

What the button or its shortcut does depends on where the cursor is:

- **Text is selected:** it is put between the marks, which are selected with it, so that an arrow key goes past all of it. If the selection is in such text already, or is all of it (with or without its marks), the marks are taken away.
- **In a word:** the word is put between the marks, and the cursor stays where it was in it.
- **In text that has the markup already:** its marks are taken away. At its very end, before the closing marks, the text stays as it is and the cursor goes past them instead: what is typed next is no longer bold.
- **Anywhere else:** both marks are written with the cursor between them, in a [box](#boxes) in the code editor.

Headings, lists and quotes are about whole lines: all lines of the selection get the markup, and lose it if all of them have it. A line has one kind of these at a time: a bullet that becomes a numbered item loses its bullet, a heading of another level its old one. A quote is the exception, as it can have any of them in it. Empty lines between the selected ones are left alone.

In code, a code block and math, marks are only text, so the buttons for them are disabled there and say why; the code button itself still takes the marks of code away.

Every use of a button is undone with one Ctrl+Z.

## Boxes

In the code editor, marks written without any text yet have a box between them: after Ctrl+B, one is typing in the box between `**` and `**`. **Tab leaves it**, past the closing marks, so that no arrow keys are needed to go on with the text:

1. Ctrl+I, "some ": `*some |*`
2. Ctrl+B, "very": `*some **very|***`. The box of the bold text is in that of the italic one.
3. Tab: `*some **very**|*`, still in the italic text.
4. Tab: `*some **very***|`

- **The box goes away** when the cursor leaves it in any other way (an arrow key, a click) and with Escape, which closes all of them at once. The arrow keys do nothing special. The text stays, and the marks with it.
- **One that is still empty** when it is left takes its marks with it, so that no `****` stays behind.
- **In a list**, Tab leaves the box first; without one, it indents the item as always.
- **A link** has two: Ctrl+K puts the cursor where the text goes, Tab goes on to the address, and Tab again past the link. What was selected is its text already (or its address, if it is one), and the cursor starts in what is missing. What the Insert menu writes has a box for each part to fill in, too. The value of a [field](fields.md) goes up to the end of its line, so Enter leaves its box as well.
- **Someone else typing** in the same file doesn't disturb a box: it moves along with the text around it.

These are the code editor's own snippets. The simple editor has no boxes: the marks are written with the cursor between them, and the same shortcut at the end of the text goes past them.

## Lists

Enter in a list goes on with it, as described in [The editors](viewing-and-editing.md#the-editors).

### Numbers that count themselves

A numbered list can be written without its numbers, as a dot and a space:

```markdown
. First
. Second
. Third
```

It shows 1, 2 and 3. An item can be put in anywhere, and moved, without touching the others. This is what the numbered list button writes. `. ` counts on from the item before it in the list, also across a blank line, so a list that starts with `5. ` and goes on with `. ` shows 5, 6, 7. Everything else is as with a written number: it can be indented, hold other lists, and be a task (`. [ ] `).

A dot without a space after it (`.gitignore`) is only text. Elsewhere, `. ` isn't known as a list and shows as it is written; [as CommonMark](commonmark.md), the list has its numbers.

### Written numbers

A list with written numbers works as in any Markdown. When Enter puts an item in the middle of one that counts up, the items after it count on, in the same step (one Ctrl+Z undoes both). Where a number gets longer by that (9 to 10), what is in its item moves in by one space, so that it stays in it. Nothing else changes written numbers: not deleting an item, and not changing one by hand. A list that doesn't count up one by one (`1.` on every item, as some write it) is left alone.

## Folding

In the code editor, the arrow next to a line number folds what belongs to that line. In a Markdown file, these fold:

- **A heading**, with everything up to the next heading of the same or a higher level: its [section](viewing-and-editing.md#sections).
- **A line (`---`, `***`, `___`)**, with everything up to the next such line or heading, whichever comes first. It is a part of the section it is in: folding the heading above folds it too.
- **A code block**, a box (`:::`) and a longer [field](fields.md), up to its end.
- **A list item**, with what is indented below it.

`---` right below a line of text makes that text a heading, so it folds as one. What looks like a heading in a code block is none.

Alt+, folds the innermost of these the cursor is in, and unfolds it again. Alt+. (or its button) folds everything, or unfolds everything if anything is folded. What is folded isn't kept: the file opens unfolded the next time. Going to a place in folded text (a search, Ctrl+G, the pencil of the preview) unfolds it.

Other text files fold as the code editor does it for their language.

## The help of the editor

The question mark in the editor toolbar opens a dialog with up to three sections, which open and close with a click on their title:

1. **Keyboard shortcuts**, which is open at first: what the editor that is open can do, sorted by what it is for (writing, moving, selecting, searching, several cursors, folding, the size of the text), such as Ctrl+G to go to a line. In the simple editor it leaves out what only the code editor can do.
2. **Keywords and paths** (only for a Markdown file): how another entry, or a part of this file, is [mentioned](references.md): `@johndoe`, `./john.md`, `@johndoe:inplace`, `#phone`, every name after `$`, and `<@johndoe>`.
3. **Other syntax** (only for a Markdown file): what this app has besides ordinary Markdown, such as `. ` for a [numbered list](#numbers-that-count-themselves), [fields](fields.md), boxes, alerts, math and diagrams.

Ordinary Markdown (`**bold**`, `# Heading`) isn't in it: the buttons of the [editor toolbar](#the-editor-toolbar) write it, and holding the right Ctrl key shows their shortcuts.
