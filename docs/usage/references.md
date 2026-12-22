# References in files

A Markdown file can mention another entry, and show what is in it. There are two ways to name the entry:

- **a keyword** that was given to it: `@johndoe` (see [Keywords](../administration/keywords.md));
- **its path**: `./john.md`, `/people/john.md`.

```markdown
Ask @johndoe about /projects/garden.md before Friday.

The current prices: ./prices.md:inplace
```

## How a reference is written

A reference stands on its own: before and after it is whitespace, or the start or end of the text.

Punctuation at its end (`.`, `,`, `;`, `:`, `!`) isn't a part of it: "Ask @johndoe." and "see ./prices.md, then" have a reference and then the punctuation. Neither is a `)` that isn't opened in the reference, as in "(see ./prices.md)". A `?` is a part of it: it is kept free for what may follow a path one day. Where that isn't what is meant, and next to anything else, [angle brackets](#angle-brackets) say where the reference starts and ends.

Nothing in code (inline or a block), math or a diagram is a reference.

### Paths

A path always has a `/`, which a keyword never has, so the two can't be mistaken for each other.

| Written as | Leads to |
|---|---|
| `/docs/tutorial.md` | From the root |
| `./tutorial.md` | From the directory of this file |
| `../tutorial.md`, `../../tutorial.md` | From the directory above, and further up |

It is written as in an address: a space is `%20`. `#heading` may follow, to lead to a heading. A `/` alone, and one that starts with `//`, is ordinary text, and so is a path with a character that means something in Markdown and that an address can't have as it is (`*`, `|`, `[`, `]`, `{`, `}`, `^`, `"`, `` ` ``, `\`, `<`, `>`): "`**see ./a.md**`" stays bold text.

The path may have the short name of a [redirect](../preferences/redirects.md) in it, and then is a reference to its target. One that leads to another site is a link.

### The three types

| Type | Shows |
|---|---|
| `default` | The text in the color of the text around it, with a dotted line below. It opens [a card](#the-card) with what is in the entry |
| `link` | An ordinary blue link |
| `inplace` | What is in the entry, [in place of the reference](#in-place) |

A path is of the type `default`, a keyword of the type its configuration says. `:` and a type after a reference choose another one for this time: `@johndoe:link`, `./prices.md:inplace`.

What can't be shown as its type says is shown as a link: a directory, a PDF, a file of code, anything that is neither Markdown nor an image, video or audio file. In the text of a link, a reference is only text.

### Angle brackets

A reference may be put into `<` and `>`. The brackets, and whatever space is inside them, aren't shown; what is around them stays exactly as it is written, and may be anything:

| Written as | Shows |
|---|---|
| `Is it <@johndoe>?` | Is it @johndoe? |
| `text < @johndoe> other text` | text @johndoe other text |
| `(<@johndoe>)` | (@johndoe) |

Brackets around anything that isn't a reference stay as they are. A keyword can be set to only count in brackets.

### Other text for it

`[some text](@johndoe)` shows "some text" in place of the keyword, and otherwise works the same, also with a type: `[some text](@johndoe:link)`. (For `inplace` the text does nothing.)

A link to a path, `[some text](./john.md)`, is the ordinary link it always was, unless a type is added: `[some text](./john.md:default)`. A link without a `/` that is no keyword, `[some text](john.md)`, leads to the `john.md` in the same directory, as in any Markdown; where `john.md` is a keyword too, the keyword counts.

### Writing it as text

A backslash before it makes a reference ordinary text: `\@johndoe` shows "@johndoe". Two show a backslash and then the reference: `\\@johndoe`.

## What isn't found

| Reference | Shown as |
|---|---|
| A keyword that isn't one here, or whose entry may not be read | The text as it is written, like any other |
| A keyword that [two entries have](../administration/keywords.md#the-same-keyword-twice) | The text as it is written, in red |
| A path that leads nowhere, or to an entry that may not be read | The text as it is written, in red (of `[some text](./x.md:link)`, the "some text") |
| An entry that needs a [password](../administration/passwords.md) | A link, which asks for the password |

The end of an HTML element, such as `</b>`, is written like a path in angle brackets, but stays ordinary text where it leads nowhere. At most 1,000 different paths of one file are looked up; the rest are ordinary text.

So the same file can look different to two readers. Nobody is told that something is there that they may not see.

## The card

Pointing at a reference of the type `default`, or moving the focus onto it, opens a card next to it with what is in the entry: the rendered file, or the image, video or audio file. It scrolls where there is more than fits, and stays open while the mouse is over it. Moving away or Escape closes it. References inside a card are links.

Clicking the reference, or Enter, opens the entry itself. On a touch screen, a tap opens the card, a second one right after it the entry, and tapping elsewhere closes the card. Shift and a click, and holding a finger, open the [peek](browsing.md#peek), as on any link to an entry.

## In place

With `inplace`, the text of the other file takes the place of the reference before anything is rendered: the page is shown as if that text had always been written there. With "12 €" in `price.md`, "It costs <./price.md:inplace>." shows "It costs 12 €.", and half of a table can come from another file.

An image, video or audio file is put in as `![…](…)`, which shows it. Anything else is a link. All of the file is put in, also where a `#heading` follows the path. What is edited live in the other file and not saved yet counts, as on its own page.

Line breaks at the start and the end of the text that is put in are left out, so that it fits into a line; what is around the reference stays ([angle brackets](#angle-brackets) and `includeWhitespace` say how much whitespace there is). Being put in changes nothing else about the text, which has consequences both ways:

- Markdown that only counts at the start of a line (a heading, a list, a table) needs the reference to be at the start of one.
- What is open at its end goes on after it: a code block that isn't closed takes in the rest of the file.
- Only its first line is indented as the reference is. In a list, text of several lines ends the item.
- Link definitions, abbreviations and footnotes are shared by all of the text.

Only where things lead is kept from the file they were written in: the links, images, paths and keywords of the text that is put in are those of its own directory (a link to a `#heading` stays one within the page, which has the headings of both). So is the [pencil](viewing-and-editing.md#markdown): next to a part that starts in the other file, it opens the editor of that file.

A text that is put in can have references `inplace` of its own, up to 5 deep (an admin can change that, see [Limits](../administration/limits.md)). One that would put in a file that is being put in already (one that puts in itself, or two that put in each other) is shown as a link, and so is whatever is more than 100 in one file or makes it larger than may be [rendered](../administration/limits.md). So it always ends.

While a file is open, its own changes show at once, as always. A change of what is put in shows once the page is loaded again, its connection was lost for a moment, or the file itself changes.

## In the editors

A reference is colored in the code editor and in the simple editor: a keyword in its own color, a path that leads somewhere in green, and what would be red in the rendered file in red.

## Earlier states

In an [earlier state](../administration/history.md) of a file, every reference is a link (also `inplace`), found by the keywords as they are now and leading to the entry as it was then. Whether a path leads anywhere isn't looked up there.
