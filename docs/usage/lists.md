# Lists

A list is a directory whose Markdown files all describe the same kind of thing: people, books, events. A *definition* says which [fields](fields.md) such a file has, and the directory is shown as a table of them. The files in it are the *items* of the list. How a list is set up is in [The definition of a list](../administration/lists.md).

For example, `/people` with the fields `born`, `status` and `phone`:

| Name | Birthday | Status | Phone |
|---|---|---|---|
| John Doe | 1990-04-12 | friend | +43 660 1234567 |
| Jane Roe | 1985-11-02 | family | |

Items are ordinary Markdown files. They are opened, edited, saved, renamed, mentioned and kept in the history like any other, and stay readable without the list.

## In a listing

The directory that a list is in shows it under **Lists**, between its directories and its files, with a list as its icon (`fa-regular fa-rectangle-list`). It is a directory in everything else: its number goes on from those of the directories, it is selected with them, and the runner goes into it.

A list that the user may not open is shown among the directories with a lock, as any directory. That it is a list isn't told.

## The page of a list

The Markdown files directly in the list are its items, each a row of the table. Subdirectories, other files and media are in their own sections, as in any directory.

- **The first column is always the name of the item:** its [title](../preferences/listing.md#titles) (the first `# Heading`, unless another is set), or the name of its file. It opens the item, and stays in sight where the table scrolls sideways, such as on a phone. There is no icon before it, as all items are Markdown files.
- **The other columns are the fields**, in the order of the definition. A field can be left out of the table. A column is as wide as its values need, up to a limit, unless the definition gives it a [width](../administration/lists.md#a-field). A value that is wider is cut to one line, with "…" at its end, unless the definition has it [go on in new lines, or scroll](../administration/lists.md#longer-values-in-the-table).
- **Several values** are below each other in their cell. A field that is empty or isn't there is an empty cell.
- **Values are shown as in the rendered file**, with their formulas and [references](references.md). Of a value of more than about 1,000 characters only the start is there, with "…" after it.
- **What is put [in place](references.md#in-place)** is in the table too, if it is a single line of at most 1,000 characters, or a picture: a keyword for a separator, say. A longer file has no room in a cell and is a link there, and so is any field of the type [`reference`](../administration/lists.md#how-a-reference-is-shown), which has the title of the entry.
- **A value that doesn't fit its type** is shown as it is written, in red. So it is in the rendered file, except for a longer value where only one line is allowed: that stays Markdown there.
- **An item that the user may not open** has its name and its lock, and no values.
- **[Pinned](../preferences/listing.md#pinned) items** are the first rows of the table, with a small pin after their name. They stay at the top whatever the table is ordered by, and are ordered among themselves.
- **Alt and a click on a value** opens the item in the editor, with the cursor at that character, as in the [rendered file](viewing-and-editing.md#markdown); beside the value, or in an empty cell, it is at the field. If the item doesn't have the field, the editor starts where it usually does. With Ctrl too, or with the middle button, it opens in a new tab.

Numbers, boxes and shortcuts are those of [any listing](browsing.md#directories).

### Order

A click on the head of a column orders the items by it, a second click turns the order around, and a third one clears it: the items are in their usual order again, that of the option [`ordering`](../preferences/listing.md#order). Where the usual order is by that column already, clicks only go back and forth between the two directions. An order that isn't the usual one opens the list with `?ordering.by=field:born`, so the address can be kept as a bookmark. An order for everyone, or for oneself, is the option [`ordering`](../preferences/listing.md#order). Where the configuration [forces](../preferences/layers.md) an order, the heads don't change it.

Values are ordered by their type: numbers by their size, dates by time, a choice in the order of its values in the definition, text by the alphabet, a reference by the alphabet as it is written. A field with [several types](../administration/lists.md#several-types) has them in groups, where days with and without a time are together, and so are all numbers. Of several values, the first counts. Items without a value come last in either direction, after those whose value doesn't fit. Where two are the same, their names decide.

## A new item

**New item** (Shift+N) is above the table, in blue, as it is what is done most in a list. It makes a file as in any directory, with the fields of the definition already in it, and opens it in the editor:

```markdown
# 

born:: 
status:: friend
phone:: 

about::

::
```

The fields are in the order of the definition, with their defaults. That order is only a start: fields may be moved, and any text may be between them. An empty field that isn't needed can stay or be deleted, which is the same.

Every way the app makes a new file in the list does this, also [by an address](../development/url-parameters.md#creating-by-an-address). A file that is uploaded, copied or moved into the list stays as it is.

**A new subdirectory** is an ordinary directory. One that is a list with the same fields is made with **Create other...** (Alt+N) and then **List...** (see [Creating something else](organizing.md#creating-something-else)).

## Items that don't follow the definition

An item follows the definition if:

1. every required field has a value;
2. every value fits the type of its field;
3. only a field that may have several values is there more than once;
4. it has no field that the definition doesn't have.

**An item that doesn't is saved all the same**, by Save and by auto-save. Nothing written is ever refused or lost because of the definition, and nobody has to finish an item at once. Such items are there in any case: the definition changes, files are uploaded or changed on the server.

Whoever may change the item sees a notice above it, in the editor and in the rendered file, with each reason and its line: "Line 3: `born` is not a valid `DateOnly`, such as `2026-12-13`". A click on a reason goes to the line, and the code editor underlines it. The notice follows what is written, and goes away once the item follows the definition. Others don't see the notice, as they can't do anything about it.

In the table, such an item has a mark after its name, also only for whoever may change it.

A [reference](references.md) that leads nowhere is no reason: it is shown in red, as in any file. Otherwise deleting `/dogs/rex.md` would mark every item that mentions it.

### When the definition changes

When a definition is saved with other fields than before, the items can follow it. Whoever saves it is [asked first](../administration/lists.md#changing-the-items-too), and is told what would change in how many items:

| In the definition | In the items |
|---|---|
| A field was **renamed** | It has the new name. Its value stays |
| A field is **new** | Every item gets it, with its default or empty, where the definition has it: after the field before it, wherever the item has that |
| A field was **removed** | Where it is empty, it is removed. A value is only deleted if that is asked for |

Everything else in an item stays exactly as it is, and so does an item that:

1. didn't follow the definition before: nobody can tell what is meant in it;
2. whoever saves the definition may not open or change.

The items can also be left as they are. If `phone` becomes `mobile` then, they still have their `phone`, are marked, and show it in the rendered file by its name. It isn't in the table, as it is no column any more. Once the field is renamed in the item, or the definition has it again, it counts like any other. A removed field whose value was kept is the same.

Only the fields are changed, not what mentions them: `./john.md#phone` in another file leads to a [section](fields.md#a-field-on-its-own) that isn't there any more. A value is never converted, so if `int` becomes `DateOnly`, the items have to be changed by hand.
