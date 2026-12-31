# References in files

A Markdown file can mention another entry, and show what is in it. There are two ways to name the entry:

- **a keyword** that was given to it: `@johndoe` (see [Keywords](../administration/keywords.md));
- **its path**: `./john.md`, `/people/john.md`.

Both can name only a part of it: a [section or a field](#a-field-of-the-entry), `@johndoe#phone`, or [something about it](#something-about-the-entry), `@johndoe$title`. With nothing before it, `#phone` or `$title`, it is a part of [the file itself](#of-the-file-itself).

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

It is written as in an address: a space is `%20`. The name of a [section](viewing-and-editing.md#sections) may follow, `./shop.md#prices`, to lead to it. A `/` alone, and one that starts with `//`, is ordinary text, and so is a path with a character that means something in Markdown and that an address can't have as it is (`*`, `|`, `[`, `]`, `{`, `}`, `^`, `"`, `` ` ``, `\`, `<`, `>`): "`**see ./a.md**`" stays bold text.

The path may have the short name of a [redirect](../preferences/redirects.md) in it, and then is a reference to its target. One that leads to another site is a link.

### The three types

| Type | Shows |
|---|---|
| `default` | The text in the color of the text around it, with a dotted line below. It opens [a card](#the-card) with what is in the entry |
| `link` | An ordinary blue link, which opens [the card](#links) too |
| `inplace` | What is in the entry, [in place of the reference](#in-place) |

A keyword can have [a color of its own](../administration/keywords.md#giving-an-entry-keywords), which its card or link then has instead.

A path is of the type `default`, a keyword of the type its configuration says. `:` and a type after a reference choose another one for this time: `@johndoe:link`, `./prices.md:inplace`.

What can't be shown as its type says is shown as a link: a PDF, a file of code, anything that is neither Markdown nor an image, video or audio file. A directory has a card, which lists what is in it, but can't be put in place. An audio file has no card, as there is nothing to see: with `default` it is a link. So is an entry whose card is [switched off](#switching-it-off). In the text of a link, a reference is only text.

### A field of the entry

`#` and the name of a [field](fields.md) shows the value of that field. With `phone:: +43 660 1234567` in `john.md`:

| Written as | Shows |
|---|---|
| `Call @johndoe#phone` | Call +43 660 1234567, which opens the [card](#the-card) and leads to the field |
| `Call @johndoe#phone:link` | The same as a blue link |
| `Call @johndoe#phone:inplace` | The value [in place](#in-place), as if it were written there |

- The value is shown as plain text, without its formatting. Several values of one field are shown with commas between them. In a [list](lists.md), a value that isn't Markdown is shown as it is written.
- References in the value show there what they show in their own file, as plain text: with `phone:: @office#phone` in `john.md`, `@johndoe#phone` shows the phone of the office. So do those in a title, wherever it is shown: by [`$title`](#something-about-the-entry), in the [listing](../preferences/listing.md#titles), the runner, the suggestions and the title of the browser's tab. Up to 5 values go through each other like this (an admin can change that, see [Limits](../administration/limits.md)); what is deeper, or goes round in a circle, stays as it is written. One that would put in more than a line is shown as a link is.
- What doesn't fit into a line stays as the reference is written: a value of several lines, or one with more than 255 characters. So do an empty field, and a heading (`./shop.md#prices`), which has no value.
- The value is that of the file as it is saved.

### Something about the entry

`$` and one of these names shows something about the entry. For `/people/john.md`, which starts with "# John Doe":

| Written as | Shows | |
|---|---|---|
| `$title` | John Doe | What the [listing](../preferences/listing.md#titles) shows it as: its title, or its name if it has none. |
| `$name` | john | Its name, without the extension of a file |
| `$fileName` | john.md | Its name |
| `$path` | /people/john.md | |
| `$directory` | /people | The path of the directory it is in |
| `$modified` | 2026-12-28 | The day it was last changed, by the clock of the server |
| `$created` | 2026-10-04 | The day it was made, where [that is known](information.md#a-file) |
| `$size` | 2.4 KiB | How large the file is. Not of a directory |

So "Ask @johndoe$title before Friday" shows "Ask John Doe before Friday". It works for any entry, also a directory or an image: `./photos$name`.

- It is still a reference to the entry, of the same [type](#the-three-types) as without it: the text opens the card, or is a link. With `:inplace` it is only text: `@johndoe$title:inplace`.
- It wins over the title that a keyword or the field of a list [is given](../administration/keywords.md#giving-an-entry-keywords).
- Where there is nothing to show (the size of a directory), it stays as it is written, and still leads to the entry; with `:inplace` it is red.
- The names are written exactly like this, in small letters but for the `N` of `$fileName`. Any other `$` is an ordinary character of the path. If a file is really called `notes$title`, its path is written `./notes%24title`.
- It can't follow a section: `./john.md#phone$title` is the section `phone$title`.

### Of the file itself

Without a keyword or a path before it, `#` and `$` are about the file they are written in. With the title "John Doe" and `phone:: +43 660 1234567` in it:

| Written as | Shows |
|---|---|
| `Call me: #phone` | Call me: +43 660 1234567, as `./john.md#phone` does in `john.md`: with the card, and leading to the field |
| `See #prices` | See #prices, which leads to that [section](viewing-and-editing.md#sections) of the file |
| `$title was here` | John Doe was here. It is only text, as it would only lead to where the reader is. `$title:link` is a link |

- **What the file doesn't have is ordinary text**, never red: `#todo` without a section of that name, `$5`, or `$created` where that isn't known. So a word like `#todo` becomes a reference once the file gets a heading "Todo".
- **A heading needs a space after its `#`**, as in any Markdown: `# phone` is a heading, `#phone` a reference. `##phone` is neither.
- The types work as for any other: `#phone:inplace`, `$modified:link`, `<#phone>`. In a link, they need one: `[call me](#phone:default)`, as `[call me](#phone)` is the ordinary link it always was.
- A value and the title are those of the text as it is shown, also while it is being edited and not saved yet.
- In a file that is put [in place](#in-place) in another, they stay about the file they are written in.
- Three things are different elsewhere: in the [table of a list](lists.md#the-page-of-a-list), `#` only finds fields, no headings; in an [earlier state](#earlier-states), `$title` is ordinary text; and a field of the type [`reference`](../administration/lists.md#types) can't have either, as it is about another entry.
- `$` also starts math. One of the names above that stands on its own counts as the name: `$size = 3$` isn't math, `${size} = 3$` is.

**A file's own keyword does nothing in it.** In `john.md`, which has the keyword `@johndoe`, the text "@johndoe was here" stays as it is written, without a card or a link, and so do `@johndoe#phone`, `@johndoe$title` and `@johndoe:inplace`. If another entry has the same keyword, that one is meant there. The keyword of a directory works in the files in it, and a path to the file itself (`./john.md`) works as any other.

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

A backslash before it makes a reference ordinary text, whatever it starts with:

| Written as | Shows |
|---|---|
| `\@johndoe` | @johndoe |
| `\garden`, whether or not `garden` is a keyword | garden |
| `\<@johndoe>`, `<\@johndoe>` | <@johndoe> |
| `[some text](\john.md)`, with the keyword `john.md` | An ordinary link, to the `john.md` in the same directory |
| `\\@johndoe`, `\\garden` | A backslash, and then the reference |

A backslash at the start of a word is never shown, also where the word is nothing but text without it. So a word can be written this way without knowing whether it is a keyword, or will be one. It counts for anything a word can start: `\https://example.com` is no link, `\1. April` no list, and `\born:: 1990` no [field](fields.md).

The start of a word is where whitespace, an opening bracket or quotation mark, or a mark such as `**` is before it. In the middle of one (`C:\notes`), before whitespace and in code, a backslash is a character like any other. Before punctuation it is left out everywhere, as in any Markdown.

## What isn't found

| Reference | Shown as |
|---|---|
| A keyword that isn't one here, whose entry may not be read, or that is of the file itself | The text as it is written, like any other |
| `#` or `$` of [the file itself](#of-the-file-itself) with something it doesn't have | The text as it is written, like any other |
| A keyword that [two entries have](../administration/keywords.md#the-same-keyword-twice) | The text as it is written, in red |
| `inplace` of a section that the file doesn't have, or of [something](#something-about-the-entry) the entry doesn't have | The text as it is written, in red. (`default` and `link` lead to the file) |
| A path that leads nowhere, or to an entry that may not be read | The text as it is written, in red (of `[some text](./x.md:link)`, the "some text") |
| An entry that needs a [password](../administration/passwords.md) | A link, which asks for the password |

The end of an HTML element, such as `</b>`, is written like a path in angle brackets, but stays ordinary text where it leads nowhere. At most 1,000 different paths and keywords of one file are looked up; the rest are ordinary text.

So the same file can look different to two readers. Nobody is told that something is there that they may not see.

## The card

Pointing at a reference of the type `default` opens a card with what is in the entry: the rendered file, the image or video (which plays without sound), or for a directory the entries in it that the reader may open, in the order of its [listing](../preferences/listing.md#order). It opens as soon as it is loaded, without a delay. It stands at the bottom right of the mouse and follows it; where there isn't enough room, it stands at the left of the mouse, above it, or both. It is as large as fits there comfortably. What doesn't fit isn't shown: the card is for a look, not for reading, so it doesn't scroll and nothing in it can be clicked. Moving away from the reference or Escape closes it. Moving the focus onto a reference with the keyboard opens the card too, below or above the reference.

With a [section](viewing-and-editing.md#sections), `./shop.md#prices`, the card shows that section only. If the file has no such section, it shows the file from its start.

| | Mouse and keyboard | Touch screen |
|---|---|---|
| The card | Pointing at the reference, or moving the focus onto it | A tap |
| The entry itself | A click, or Enter | A double tap, or another tap while the card is open |
| The [peek](browsing.md#peek) | Shift and a click | Holding a finger on it |
| Closing the card | Moving away, or Escape | A tap somewhere else, or scrolling |

| Desktop, light | Phone, dark |
|---|---|
| ![The card of a reference](../screenshots/reference-card-desktop.png) | ![The card of a reference on a phone](../screenshots/reference-card-phone.png) |

### Links

An ordinary link of a Markdown file to an entry of the app has the card too: `[prices](./prices.md)`, `[prices](/shop/prices.md#sale)`, one with a definition, and a reference that is shown as a link (`@johndoe:link`). It looks like any other link, and a tap on a touch screen opens the entry at once. There is no card where the reader may not open the entry, for a link through the short name of a redirect, for one with a query (`./prices.md?history`), and for a full address (`https://…`), even one of the app itself.

### Elsewhere in the app

The names of entries have the same card wherever they are listed:

1. In a [directory](browsing.md#directories): the directories, the files, those under **Pinned**, the items of a [list](lists.md), and the names below the pictures of the media. The [redirects](../preferences/redirects.md#in-the-listing) that lead to an entry have the card of that entry.
2. Under **Recently opened**.
3. In the [runner](browsing.md#the-runner), where the chosen result has it at its right.
4. In the list of the open tabs, and in that of the [usable keywords](../administration/keywords.md#the-keywords-button).
5. In the [breadcrumb](browsing.md#directories), for the directories above.
6. At the buttons of the toolbar that lead to an entry: the arrow up to the directory above, and the arrow back to the file or directory on the pages of its configuration, preferences and list. In the editor of a Markdown file, the preview button shows the file as it was last saved.

Two things are different there. What hovering the name says otherwise (the file name of an entry with a title, where a redirect leads) is the first line of the card, instead of a tooltip over it. On a touch screen a tap opens the entry at once, as it always did: there is no card.

An entry that is locked or zipped has none, and neither do the entries of [earlier states](browsing.md#earlier-states).

### Switching it off

The option [`showInCard`](../preferences/options.md) says whether an entry is shown in a card. Set to `false` for a directory it counts for everything in it, and in the user's own preferences of the root for everything they see. Where it is off, a reference of the type `default` is a link, and no link has a card.

### What it never does


A card never asks for anything: if the entry can't be shown any more (it was deleted, locked or zipped since the page was loaded), it says so. Clicking the reference then does what it always does. In a [peek](browsing.md#peek), Escape closes an open card first, and then the peek. A card is never printed.

## In place

With `inplace`, the text of the other file takes the place of the reference before anything is rendered: the page is shown as if that text had always been written there. With "12 €" in `price.md`, "It costs <./price.md:inplace>." shows "It costs 12 €.", and half of a table can come from another file.

An image, video or audio file is put in as `![…](…)`, which shows it. Anything else is a link. What is edited live in the other file and not saved yet counts, as on its own page.

With a [section](viewing-and-editing.md#sections), only what is in it is put in, without its heading: `./shop.md#prices:inplace`. Link definitions, abbreviations and footnotes that are written elsewhere in that file don't come along. Where the file has no such section, the reference is shown in red.

Line breaks at the start and the end of the text that is put in are left out, so that it fits into a line; what is around the reference stays ([angle brackets](#angle-brackets) and `includeWhitespace` say how much whitespace there is). Being put in changes nothing else about the text, which has consequences both ways:

- Markdown that only counts at the start of a line (a heading, a list, a table) needs the reference to be at the start of one.
- What is open at its end goes on after it: a code block that isn't closed takes in the rest of the file.
- Only its first line is indented as the reference is. In a list, text of several lines ends the item.
- Link definitions, abbreviations and footnotes are shared by all of the text.

In a list, a field of the type `reference` can put a whole item in place as its value, which [stays in the field](../administration/lists.md#how-a-reference-is-shown).

Only where things lead is kept from the file they were written in: the links, images, paths and keywords of the text that is put in are those of its own directory (a link to a `#section` stays one within the page, which has the headings of both). So is the [pencil](viewing-and-editing.md#markdown): next to a part that starts in the other file, it opens the editor of that file.

A text that is put in can have references `inplace` of its own, up to 5 deep (an admin can change that, see [Limits](../administration/limits.md)). One that would put in what it is in itself (a file that puts in itself, or two that put in each other) is shown as a link; a file can put in another section of its own. A link, too, is whatever is more than 100 in one file or makes it larger than may be [rendered](../administration/limits.md). So it always ends.

While a file is open, its own changes show at once, as always. A change of what is put in, or of a value that a reference shows, shows once the page is loaded again, its connection was lost for a moment, or the file itself changes.

## In the editors

A reference is colored in the code editor and in the simple editor: a keyword in its own color, a path that leads somewhere in green, and what would be red in the rendered file in red. In a list, a field of the type `reference` can [give them another color](../administration/lists.md#how-a-reference-is-shown). Colors are [made readable](../administration/keywords.md#giving-an-entry-keywords) for the theme as in the rendered file.

- What is colored is what is a reference in the rendered file: not one in the text of a link or in code, nor a keyword of an entry that the reader may not open. A link that leads by a reference (`[text](@johndoe)`) is colored as a whole.
- The colors follow a moment after the last key. A reference keeps its color until then, also when it is moved.
- A change elsewhere (another file gets the keyword, or is deleted) shows with the next change of the text, or once the page is loaded again.
- The file as [Markdown for elsewhere](commonmark.md) has no colors.

### Suggestions

While a reference is typed in the code editor, a list suggests how it can go on:

| Typed | Suggested |
|---|---|
| `@` | The [keywords](../administration/keywords.md) that count in this file, with the title of their entry. Not its own |
| `./`, `../people/`, `/` | What is in that directory, with its title. After a directory is taken, what is in it follows |
| `@johndoe#`, `./shop.md#` | The [fields](#a-field-of-the-entry) of the file with their values, and its [sections](viewing-and-editing.md#sections) |
| `@johndoe$`, `./shop.md$` | What there is to show [about the entry](#something-about-the-entry), with what it is |
| `#`, `$` | The same of [the file itself](#of-the-file-itself). Not after a `#` at the start of a line, which mostly becomes a heading: there, Ctrl+Space opens the list |
| `@johndoe:`, `./shop.md:`, `#phone:` | The [types](#the-three-types) |

- Typing on narrows the list, also by the title: `@doe` finds `@johndoe`, whose entry is called "John Doe". Enter or Tab takes what is selected, Escape closes the list.
- Right after one of these characters nothing is selected yet, so that Enter still starts a new line after "Ask @johndoe:". So it does where what is selected is written out already. The arrow keys select, and so does typing on.
- Ctrl+Space opens the list anywhere, also for a keyword that starts with a letter. By itself it only opens after the characters above, not while ordinary words are typed.
- It works in [angle brackets](#angle-brackets) and as the target of a link (`[text](@jo`) too. A keyword that [only counts in brackets](../administration/keywords.md#giving-an-entry-keywords) is put into them.
- Characters that a path can't have as they are, such as a space, are written as in an address (`%20`).
- Only entries are suggested that the reader may open and that are listed for them. What needs a password or is in a zipped directory isn't, nor is a keyword that two entries have, nor the short name of a redirect.
- At most 1,000 are suggested at once. Typing on finds the others.
- There are none in blocks of code or math, in the simple editor, and for whoever may not change the file.

## Earlier states

In an [earlier state](../administration/history.md) of a file, every reference is a link (also `inplace`) as it is written, without values, found by the keywords as they are now and leading to the entry as it was then. Whether a path leads anywhere isn't looked up there.
