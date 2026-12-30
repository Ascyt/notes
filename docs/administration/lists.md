# The definition of a list

A [list](../usage/lists.md) is a directory with a definition: a file called `.listdef.json` in it, which says which [fields](../usage/fields.md) the Markdown files directly in the directory have. This page is about writing it.

## Editing

The clipboard icon in the toolbar of a directory (`fa-solid fa-clipboard-list`, or `l`) opens its definition at `?listdef`, in an editor like that of the [configuration](configuration.md#editing).

- **Making a list:** in a directory without a definition, the editor has one without fields. Directly inside of another list, it has `"fieldsFrom": ".."` instead, which takes [the fields of that list](#the-fields-of-another-list). Saving it makes the directory a list. Its files stay as they are.
- **Making a new directory that is a list** is done with [**Create other...**](../usage/organizing.md#creating-something-else) below a listing, also with [the fields of the list it is in](#subdirectories-of-a-list).
- **JSON description** below the editor (Alt+1) lists every property with its type and what it does, also those of a field.
- **Saving** checks the text completely, says what is wrong, and saves it as written, but for [`renamedFrom`](#changing-the-items-too), which is taken out. If the items could follow what changed, it [asks](#changing-the-items-too) whether they should.
- **Making it an ordinary directory again:** the bin icon (or `Delete`) deletes the definition, after asking. The items stay as they are, with their fields.

Whoever may open the list may also open its definition, read-only, as most of it is seen in the table anyway. That includes the comments and the directories of `to`, so nothing belongs there that not every reader of the list may know. Changing it is changing how every item is shown and checked, so it needs what saving the [configuration](permissions.md#what-they-mean) of the directory needs (`configAllow`). In a directory that is no list, only who may make it one has the icon.

### Changing the items too

A definition with other fields than before is a reason to change the [items](../usage/lists.md#when-the-definition-changes). Saving it then opens a dialog, with nothing saved yet, that has a line for each change, and how many items it affects:

- **Renamed:** `phone` is `mobile` now, in 12 items.
- **New:** `email` is added to 14 items, with its default.
- **Removed:** `fax` has a value in 5 items. **Also delete these values** is off: they are kept, and those items no longer follow the definition. Where the field is empty, it is removed in any case.

If [other lists use the definition](#the-fields-of-another-list), the dialog names those that you may open, and the numbers are those of all lists together.

Below are the items that stay as they are, and how many won't follow the new definition even so (as a new field is `required` and has no default, say). There are three ways on:

1. **Save and change the items** does all of it, in every list that uses the definition. It is one [storage operation](../development/storage-operations.md) and one change in the [history](history.md): either the definition is saved and all of these items are changed, or nothing is.
2. **Save without changing items** saves only the definition. This can't be made up for by saving it again, as the items don't follow the definition they would be compared with any more. Saving the definition as it was before, and then the new one, can.
3. **Cancel** goes back to the editor.

There is no dialog if no item would change, such as for a new `title`.

**That a field was renamed has to be said**, as a new name could also be another field: with `renamedFrom`, the name it had. The editor adds it by itself once the cursor leaves a name that was changed. It only counts while the definition is saved, where the one before has a field of that name and not the new one. After that it would do nothing, so what is saved doesn't have it any more, whether the items were changed or not, and it is gone from the editor too. (One that was written into the file on the server stays there until the definition is saved in the app.)

```jsonc
"fields": {
    "mobile": { "type": "line", "renamedFrom": "phone" }
}
```

## The file

JSON, in which comments are allowed (`//` and `/* */`). Everything is checked strictly: an unknown or repeated property, or a value of the wrong type is an error.

```jsonc
{
    "version": "1.5.0",
    "fields": {
        "born": { "type": "DateOnly", "title": "Birthday", "required": true, "fixedWidthPercent": 15 },
        "status": { "type": "choice", "values": ["family", "friend", "work"], "default": "friend" },
        "phone": "line", // the same as { "type": "line" }
        "met": ["DateOnly", "DateTime"], // a day, with or without a time
        "pets": { "type": "reference", "to": ["/dogs", "/cats"], "many": true },
        "about": { "type": "text", "overflow": "wrap" }
    }
}
```

- **`version`** is the version of the format of this file, counted apart from that of `.config.json` and kept up to date in the same way (see [Versions and migrations](configuration.md#versions-and-migrations)).
- **`fieldsFrom`**, in place of `fields`, takes them from [another list](#the-fields-of-another-list). A definition has one of the two, never both.
- **`fields`** has the fields by their [names](../usage/fields.md#names), in the order they are shown and written into a new item. Two names that differ only in case are an error. A field that needs nothing but its type, or its [types](#several-types), can be written as that alone.

The name of an item is no field: it is the title of the file, its `# Heading`.

A property that no type of the field has, such as `min` of a `line`, is an error. The values in `default`, `min` and `max` are texts, as in a file (`"1.50"`); numbers and `bool`s may also be written as JSON has them (`1.50`, `true`).

### The fields of another list

Two lists can share a definition, so that it is written in one place only. In `/friends`:

```jsonc
{
    "version": "1.5.0",
    "fieldsFrom": "/people"
}
```

`/friends` is a list with the fields of `/people`, and follows every change of them at once. The path is that of the directory, from the root (`/people`), or from the directory of this definition (`./people`, `../people`).

- **It is the definition that is shared, not the items.** The table of `/friends` shows only the files in `/friends`.
- **Relative paths** in the fields (`to`, or a reference as a `default`) are from the list the item is in, not from the one the fields are written in. So with `"to": ["./addresses"]`, the items of `/people` lead into `/people/addresses` and those of `/friends` into `/friends/addresses`. If all are to lead to the same place, the path is one from the root.
- **That list may take its fields from another one** in turn, but never from one that takes them from this one: such a circle can't be saved.
- **Setting it** needs that you may open that directory, and that it is a list. If you may not open it, the answer is the same as if it weren't there. A path that is saved already isn't checked again.
- **Whoever may open the list sees its fields**, also without access to the directory they are from: their names, titles and descriptions, and its path. Nothing else of it is shown.
- **When the fields change**, the items of all lists that use them [can follow](#changing-the-items-too): those that whoever saves it may change. Items of an [archived](archived-directories.md) list that is zipped at that time stay as they are, which the dialog says. A list that is inside of a zipped directory isn't even found.
- **If they can't be found** (the directory was moved or deleted, its definition isn't valid any more, or it is inside of an archived directory that is zipped), the list is shown as an ordinary directory until they can, with the same notice as for an invalid definition. The path doesn't follow a directory that is renamed or moved, as those in `to` don't. Whoever deletes a definition is told first which lists use it.

The page of a definition says where its fields are from, and which lists use them, as far as you may open those.

#### Subdirectories of a list

A directory that is created in a list is an ordinary one. To have a list with the same fields, **List...** in [**Create other...**](../usage/organizing.md#creating-something-else) makes a directory with a definition that takes them from the list it is in:

```jsonc
{
    "version": "1.5.0",
    "fieldsFrom": ".."
}
```

- **Whoever may create a directory in the list** may make such a list, also without being allowed to change definitions, as `..` gives it nothing but the fields of the list they are in. Any other path, or none (to write fields of its own), needs what changing a definition needs, as does changing or deleting it afterwards.
- **It is an ordinary definition:** delete it to have an ordinary directory, or write other fields into it.
- **A directory that is there already** becomes such a list by its definition, in which the editor offers the same text.
- **`..` is the directory above, wherever that is.** Renaming or moving the list with everything in it changes nothing. A subdirectory that is moved out of it takes the fields of the directory it is in then, or is an ordinary one if that is no list.

### A field

| Property | Value | Where it isn't written |
|---|---|---|
| `type` | Its [type](#types), or a list of [several](#several-types) | Needed |
| `title` | What it is called where it is shown | Its name |
| `description` | What it is for, as the tooltip of its title | None |
| `required` | `true`: an item without a value doesn't follow the definition | `false` |
| `many` | `true`: it may have several values | `false` |
| `default` | What a new item has, written as in a file. With `many`, it may be a list of values. It has to fit the type, its limits included | Empty |
| `renamedFrom` | The name it had before, for the [items](#changing-the-items-too) that still have that. Not the name of a field that is in the definition, and not the same for two fields | |
| `column` | Whether it is a column of the table | `true` |
| `overflow` | What happens to a value that is wider than its column: `"cut"`, `"wrap"` or `"scroll"` (see [Longer values in the table](#longer-values-in-the-table)) | `"cut"` |
| `fixedWidthPercent` | How wide its column is, in percent of the width that is seen of the table, on a phone as well: a number above 0, at most 100 (`12.5`), and at most 100 for all columns together. If the other columns don't fit next to it, the table scrolls sideways | As wide as its values need |
| `min`, `max` | The smallest and the largest value, both included. Only for numbers, `DateOnly` and `DateTime` | No limit |
| `values` | The values there are, each a string of one line, without repetition. Only for `choice`, which needs it | |
| `to` | The directories the entry may be in: from the root (`/dogs`), or from the directory of the list the item is in (`./dogs`, `../dogs`). Only for `reference` | Any entry |
| `referenceType` | [How the reference is shown](#how-a-reference-is-shown): a type (`"inplace"`), or an object. Only for `reference` | `"link"` |

#### Longer values in the table

`overflow` says what is seen of a value that is wider than its column:

1. **`"cut"`:** one line, with "…" where it is cut off. Every row is as high as one line, so that many items fit on the page.
2. **`"wrap"`:** it goes on in new lines, as many as it needs, as in the rendered file.
3. **`"scroll"`:** one line, which scrolls sideways within its cell.

In one line, a text of several lines, such as one with paragraphs or a list, has them one after the other, without the marks and the spaces that set them apart. Pictures keep their size. Several values are below each other in any case, each cut or scrolled by itself.

## Types

The types are those of C#, by their names there, upper and lower case included, wherever C# has one. Only what C# has no type for has a name of its own (`line`, `text`, `choice`, `reference`). Values are written as C# writes them, the same in every language: `19.99` with a point, without anything between the thousands.

Each type has the C# type its values have in code, so that what works with the items gets a number as a number, and an empty field as `null`.

### Text

| Type | Is | In C# |
|---|---|---|
| `line` | One line of Markdown, with [references](../usage/references.md) | `string` |
| `text` | Markdown of any length, also as a [longer value](../usage/fields.md#how-a-field-is-written) | `string` |
| `string` | One line, shown exactly as it is written: `*a*` stays `*a*`. For codes, serial numbers and the like | `string` |
| `char` | A single character, as C# counts them (most emoji are two) | `char` |
| `choice` | One of its `values`, written exactly like that | `string` |

Only `text` takes a longer value. In any other type, it doesn't fit. Only `line` and `text` are Markdown: everything else is shown exactly as it is written, but for `bool` and `reference`.

### Numbers

| Type | Is | In C# |
|---|---|---|
| `sbyte`, `short`, `int`, `long` | A whole number of 8, 16, 32 or 64 bits | The same |
| `byte`, `ushort`, `uint`, `ulong` | The same, from 0 | The same |
| `decimal` | A number with a decimal point, exact to 28 digits. For prices and anything else that is counted in tenths | `decimal` |
| `double`, `float` | A floating-point number, with about 15 or 6 exact digits. For measurements, and very large or small numbers (`6.02e23`) | The same |

`int` and `decimal` are right for most fields. A number out of the range of its type doesn't fit, and neither does `3.0` for a whole number. `NaN` and infinity are no values. A number is shown as it is written, so `1.50` stays `1.50`.

`nint` and `nuint` aren't there, as their size depends on the machine, and neither are `object` and `dynamic`, as anything fits them.

### Others

| Type | Is | In C# |
|---|---|---|
| `bool` | `true` or `false`, shown as a check mark or a cross | `bool` |
| `DateOnly` | A day by ISO 8601: `2026-12-13` | The same |
| `DateTime` | A day and a time by ISO 8601: `2026-12-13T10:42`, with seconds if needed (`2026-12-13T10:42:15`), and with a `Z` at the end for UTC. Without one it is the time of the server's time zone, which is how the two are compared | The same |
| `reference` | One [reference](../usage/references.md#how-a-reference-is-written) to an entry, by a path or a keyword, also with a section, a type, or in angle brackets. Not a link with a text of its own (`[Rex](./rex.md)`) | The entry |

A **reference** is shown as a link with the title of the entry (what the listing shows it as), unless [`referenceType`](#how-a-reference-is-shown) says otherwise. With `to`, it should lead to an entry directly in one of these directories. Where it leads elsewhere, or nowhere, it is shown in red, but the item [still follows the definition](../usage/lists.md#items-that-dont-follow-the-definition): that would depend on who looks at it, as not everyone may open every entry. Keywords have to be ones that the items can use (see [Using keywords](keywords.md#using-keywords)), and one that only counts in angle brackets needs them here too. What a [password](passwords.md) locks is a link without the title.

### Several types

A field can have several types, and a value then has to fit one of them:

```jsonc
"fields": {
    "met": { "type": ["DateOnly", "DateTime"], "max": "2026-12-31" }, // 2026-12-13 or 2026-12-13T10:42
    "owner": ["reference", "line"]                                    // @john, or: my neighbor
}
```

Any types can be together, each once. **Of those that a value fits, the most specific one counts**, wherever it is in the list: it decides how the value is shown. From the most to the least specific:

1. `choice`
2. `bool`
3. `DateOnly`, `DateTime`
4. whole numbers, those with fewer bits first, then `decimal`, `float`, `double`
5. `char`
6. `reference`
7. `string`
8. `line`
9. `text`, the only one for a longer value

So `5` in a field of `["line", "int"]` is a number, and `line` next to `string` never counts.

**A single word can be a reference**, as it can be a keyword. If there is no such keyword for whoever looks at it, the next type that the word fits counts: `owner:: Vienna` is ordinary text above, and not red. A path is always a reference (`./john.md`), and red if it leads nowhere.

**The properties of each type** are for the values of that type: `min` and `max` for numbers or for days and times, whichever they are written as, `values` for a `choice`, `to` and `referenceType` for a `reference`. A value that is a number, but too large, doesn't fit, even if the field also has `line`.

**Days and times** are compared with each other: a day is its first moment, in the server's time zone. Only as `max`, a day is all of it: with `"max": "2026-12-31"`, `2026-12-31T18:00` still fits.

A list that is [ordered](../usage/lists.md#order) by such a field has its values in groups: numbers, days and times, what is ordered by the alphabet (`line`, `text`, `string`, `char`, `reference`), a `choice`, and a `bool`. The groups are in the order in which the first type of each is written.

### How a reference is shown

`referenceType` says how the references in a field are shown, with the properties a [keyword](keywords.md#giving-an-entry-keywords) has for it, which mean the same here:

```jsonc
"fields": {
    "address": { "type": "reference", "to": ["./addresses"], "referenceType": "inplace" }, // the same as { "type": "inplace" }
    "employer": { "type": "reference", "to": ["/companies"], "referenceType": { "type": "default", "previewColor": "#c2185b" } }
}
```

| Property | Value | Where it isn't written |
|---|---|---|
| `type` | One of [the three types](../usage/references.md#the-three-types): `"default"` (a card), `"link"` or `"inplace"` | `"link"` |
| `title` | The text it is shown as, or `null` for the title of the entry. Does nothing for `inplace` | `null` |
| `color`, `editorColor`, `previewColor`, `inplaceColor` | Its colors, as for a keyword | As the keyword says, if it is one |

A keyword's other properties are errors here, as they would do nothing: a field has its own name, and nothing but the reference is in its value, so there is no text around it that spaces or brackets would matter to.

What is written closest to the reference counts, each property by itself: first the reference in the item (`./rex.md:link`), then `referenceType`, then what a keyword sets for itself, then the values above.

**Fields with fields of their own** are made with this. The inner part is an item of another list, or of the same one, and `inplace` puts it into the item that mentions it, its fields included:

```markdown
# John Doe

born:: 1990-04-12
address:: ./addresses/vienna.md
```

shows the `street` and the `city` of `vienna.md` below `address`, with a line at the side as far as the inner item goes. Whatever is in it stays in the field: a code block that isn't closed ends there, and a `::` ends nothing outside. Where both items have a field of the same name, the [section](../usage/fields.md#a-field-on-its-own) of that name is the one of the outer item.

Several items can share one, and it is written in one place only. An item put in can put in others, as deep and as many as [anywhere](../usage/references.md#in-place); one that would put in itself, such as a person who is their own ancestor, is a link there. So it always ends.

In [the table](../usage/lists.md#the-page-of-a-list), a field of the type `reference` is always a link, with `inplace` too, as a whole item has no room in a cell.

## What it applies to

- **Only the Markdown files directly in the directory** are items. A directory below is a list only if it has a definition of its own.
- **`.listdef.json` is no entry:** it is never listed, and nothing can be created, uploaded or renamed to that name.
- **It goes along with its directory** when that is copied, moved, renamed, downloaded, or unzipped from an uploaded archive, whoever does it (unless they untick it in the dialog). One in an archive that [takes its fields](#the-fields-of-another-list) from a list that whoever uploads it can't open is left out, and they are told. This is why it isn't a part of `.config.json`, which only goes along for admins.
- **Of an [archived directory](archived-directories.md)**, it is next to the archive, as the configuration is, so that the directory is known to be a list while it is zipped. It isn't encrypted with the archive.
- **It is always kept in the [history](history.md)**, as the configurations are, and as little shown there. An earlier state of a list is shown as an ordinary directory.

**A definition changed on the server by hand** counts once the app has found it, as with [configurations](jobs.md). An invalid one is never guessed at: the directory is shown as an ordinary one, and whoever may change the definition sees a notice that says so. Unlike an invalid configuration it closes nothing, as it gives no access to anything.

The values of all items are read when the app starts, together with the titles of the Markdown files, and kept in memory like those (see [Background jobs](jobs.md)), so that showing a list doesn't open every file in it.
