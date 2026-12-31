# Markdown for elsewhere

The app has Markdown of its own, where that makes more sense than the standard: keywords, files put in place, `. ` as a list. It only ever takes what is plain text in ordinary Markdown, so files from elsewhere work here. The other way around needs a translation, which this view makes: the file as Markdown that looks the same, or as close as possible, in other apps.

The Markdown icon in the toolbar of a Markdown file (or `m`), both in the preview and in the editor, opens it (`?commonMark`). As every such link, it also opens in a [peek](browsing.md#peek), with Shift and a click.

It shows the translated text in the editor, read-only. The copy icon in the toolbar (or Alt+C) puts all of it on the clipboard; where the browser doesn't allow that, it selects all of it, for Ctrl+C. The file itself is never changed. Opened from the editor in a peek, it has what isn't saved yet, as the preview does. Opened as a page, it is the file as it was saved. An earlier state of a file can be translated too.

## What it is translated to

[CommonMark](https://spec.commonmark.org), the standard that nearly every app follows. What CommonMark has no way to write is written as:

1. **GitHub's Markdown** ([its specification](https://github.github.com/gfm/)), if that has it: tables, strikethrough, task lists. Most apps know it, and HTML in its place would be hard to read and to change.
2. **HTML**, which CommonMark allows, if GitHub's Markdown doesn't have it either: `<mark>`, `<sub>`. Apps that don't allow HTML show the tags as text.

What means the same in both stays exactly as it was written. Only the rest is changed:

| In the file | Translated to |
|---|---|
| A keyword or a path (`@johndoe`, `./prices.md`) | A link with the full address: `[@johndoe](https://…/people/john.md)`, with the text the preview shows. Of `@johndoe$title:inplace`, only the text |
| A link or image that leads to another entry | The same, with the full address, as a relative one leads nowhere elsewhere |
| A file put in place (`./prices.md:inplace`) | Its text, translated too |
| A reference that leads nowhere | Its text |
| A word [with a backslash before it](references.md#writing-it-as-text) (`\garden`, `\1. April`) | The word, with a backslash where one has the same effect elsewhere: `garden`, `1\. April` |
| `. ` as a list | The numbers: `1. `, `2. ` |
| A line break in a paragraph | `\` at the end of the line, as it would be a space otherwise |
| A blank line between two items of a list | See [Lists with gaps](#lists-with-gaps) |
| HTML, which is text here | The same with `\` before each `<`, so that it stays text |
| `++text++`, `==text==`, `~text~`, `^text^`, `""text""` | `<ins>`, `<mark>`, `<sub>`, `<sup>`, `<cite>` |
| `:joy:` | The emoji itself |
| `## My title {#prices}` | `<a id="prices"></a>` before the heading, without the `{#prices}` |
| `:::warning` … `:::` | An alert (`> [!WARNING]`) of the closest kind: `info` becomes a note, `danger` a caution. Any other box becomes a quote |
| A [field](fields.md) (`phone:: 123`) | Its name in bold and its value, each on a line of its own: `**phone:** 123`. The value of a longer one is below its name. An empty one is left out. What a [list](lists.md) says about it doesn't count: a reference that is put in place only because of its field stays a link |
| An image with a caption | The image, and the caption in italics below it |
| `^^ Text` | `<small>` |
| An abbreviation | `<abbr title="…">` around every place it is in, without its definition |
| Definition lists, lists with letters or Roman numerals, tables made of lines (`+---+`) | The HTML for them |
| A video or audio file as an image | A link to it |

Alerts, footnotes, math and diagrams stay as they are: GitHub shows all of them, though its specification doesn't have them, and in other apps they are readable text.

### Lists with gaps

By CommonMark, one blank line between two items spreads the whole list out, every item as far from the next as a paragraph. Here it is a small gap at that place. The two groups of items become two lists, with a comment between them that shows as nothing, as the CommonMark specification itself suggests:

```markdown
- First
- Second

<!-- -->

- Third, after a gap
```

Numbers count on across the gap, as they do here.

## Who sees what

The translation is made for who opens it, as the preview is: a file put in place that they may not read isn't in it, and a keyword they may not know about is the text it is written as (see [References](../development/security-specification.md#references)). Copying it takes along what they may see, which someone it is sent to may not be allowed to; the links in it still ask for that person's own access.

A file that can't be rendered (very large, nested very deeply, or taking too long) can't be translated either, and the page says why instead.
