# Fields

A field is a value with a name, written into a Markdown file so that it can be found again: a birthday, a phone number, a status. The rest of the file stays ordinary text.

```markdown
# John Doe

born:: 1990-04-12
pets:: /dogs/rex.md
pets:: /cats/tom.md

Any text, anywhere between the fields.

about::
A longer value, with several paragraphs,

- lists and everything else.
::

phone:: +43 660 1234567
```

Any Markdown file can have fields, with any names. In a [list](lists.md), the files have the fields its definition says, and are shown as a table of them.

## How a field is written

- **A field is one line:** its name at the very start of the line, `::`, a space, and its value. `born::1990` and `std::vector` are ordinary text, as there is no space after the `::`.
- **A longer value** is between a line with only the name and `::`, and a line with only `::`. It may have anything in it: paragraphs, headings, lists, code.
- **Several values** are the same field written several times, as `pets` above.
- **An empty field** is a name and `::` with nothing after it, or a longer value with nothing in it.

A field ends the paragraph before it, and needs no empty line around it.

### Names

A name starts with a letter and has only letters (of any language), digits, `-` and `_`, at most 64 characters. It has no spaces, so that a sentence with `::` in it isn't taken for a field.

Case doesn't matter: `Phone::` and `phone::` are the same field, as the keyboard of a phone writes the first letter of a line large.

### Where the longer value ends

A line with only `::` ends the nearest field above it that is empty on its own line, unless another field comes between them. So a `::` that was forgotten doesn't take in the rest of the file: the field is empty, and what is below it is ordinary text.

This also means that a line in a longer value that looks like a field ends it. Where such a line is only text, it is written [as text](#writing-it-as-text). A line with only `::` that ends nothing is ordinary text.

### Writing it as text

A backslash before the name makes the line ordinary text: `\born:: 1990` shows "born:: 1990". (As [before any word](references.md#writing-it-as-text).)

Nothing in code (inline or a block), math, a diagram, a quote, a list or a box (`:::`) is a field, and neither is an indented line.

## How a field is shown

The rendered file shows the name in low emphasis and the value next to it, or below it on a phone and where the value is a longer one. Fields that follow each other directly are lined up, and several values of one name among them are shown together under that name once. An empty line between two fields keeps them apart, as it does with the items of a [list](writing-markdown.md#lists).

- **The value is Markdown** and may have [references](references.md) in it, as the rest of the file. In a list, the type of the field [may say otherwise](../administration/lists.md#types).
- **An empty field isn't shown.** It is only there in the editor.
- **In a list**, the title of the field is shown in place of its name, with its description as the tooltip.

## A field on its own

A field is a [section](viewing-and-editing.md#sections) of the file, by its name in lowercase:

| Written as | Does |
|---|---|
| `[the number](./john.md#phone)` | Opens the file at the field |
| `@johndoe#phone` | [Shows the value](references.md#a-field-of-the-entry), and the same in the [card](references.md#the-card) |
| `<@johndoe#phone:inplace>` | [Puts the value in place](references.md#in-place), without the name |

- A field that has several values is one section, which starts at the first. In place, each of its values is on a line of its own, or a paragraph of its own where one of them has several lines.
- Where a heading and a field have the same name, the name leads to the one that comes first in the file, as with two headings.
- An empty field is a section without anything in it.
- Another file [put in place](references.md#in-place) in a value is as if it were written there: of several lines, only the first is in a value of one line. A longer value takes in all of them, unless one looks like a field.

## In the editors

- The Insert menu of the [editor toolbar](writing-markdown.md#the-editor-toolbar) has **Field** and **Longer field**. In the code editor both have a [box](writing-markdown.md#boxes) for the name and one for the value.
- The code editor colors the name and the `::`, and [folds](writing-markdown.md#folding) a longer value. The colors go line by line, so what looks like a field in a box (`:::`) has them too.

## Elsewhere

In other apps, a field is an ordinary line of text that can be read as it is. [Markdown for elsewhere](commonmark.md) writes it with a bold name: `**born:** 1990-04-12`.

In an [earlier state](../administration/history.md) of a file, its fields are shown by their names, also in a list, whose definition may have been another one then.
