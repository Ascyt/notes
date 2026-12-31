# Keywords

A keyword is a name for a directory or file that a Markdown file can mention it by: with the keyword `@johndoe` on `people/john.md`, every "@johndoe" in another file shows what is in `john.md`, links to it, or is replaced by it. (In `john.md` itself it is [ordinary text](../usage/references.md#of-the-file-itself).) How files are written with them is in [References in files](../usage/references.md); this page is about setting them up, which is done with [the keywords button](#the-keywords-button).

What is set is kept in a file called `.keywords.json` in each directory, next to its [configuration](configuration.md) and its [permissions](permissions.md). A directory without one sets nothing. Three things can be set, all of them optional:

```jsonc
{
    "version": "1.2.0",                       // the version of this format, not changed by hand
    "includeFrom": [{ "path": "/people" }],   // where the keywords that the files of this directory can use come from
    "default": { "namePrefix": "@" },         // what the keywords in this directory have in common
    "keywords": [{ "name": "team" }],         // the keywords of this directory itself
    "files": [                                // the keywords of its files: only those that have some are here
        { "name": "john.md", "keywords": [{ "name": "johndoe", "title": "John Doe" }] }
    ]
}
```

A file shows the same to everyone who may read what it mentions, so keywords are no [options](../preferences.md): users can't set them otherwise for themselves.

## The keywords button

The hash in the toolbar of every directory and file (`fa-solid fa-hashtag`, `k`) opens a dialog with everything about keywords that is set for the entry. It is green if anything is, [like the buttons of the other settings](../usage/organizing.md#the-settings-of-an-entry).

![The keywords of a directory](../screenshots/keywords-desktop.png)

| | Of a directory | Of a file |
|---|---|---|
| **Keywords** | Its own ([`keywords`](#giving-an-entry-keywords)) | Its own |
| **Default values** | What the keywords of the entries in it have in common ([`default`](#what-keywords-have-in-common)) | What applies to the keywords of this file, read-only |
| **Include keywords from** | Whose keywords the files in it can use ([`includeFrom`](#using-keywords)) | Not there: the directory decides it |

1. Each part has a small code editor with the text of that property, comments included, whatever the option `editor` says, and also on phones: it completes and checks what is typed. A part that isn't set starts with a skeleton to fill in, such as `[{ "name": "" }]` on lines of its own, with the cursor in it. It counts as nothing until it is changed, and emptying a part unsets it. (`[]` in **Include keywords from** isn't the same as nothing: it [includes none](#using-keywords).) A comment can only be inside of the brackets. **JSON description** below each editor (Alt+1 for the first, and so on) lists every property with its type and its values.
2. Below the keywords is each of them as it is written in a file, with the prefixes that apply to it: `johndoe` in the list is shown as `@johndoe` where the directory sets `"namePrefix": "@"`. It follows what is typed.
3. The default values of a file are put together from all the directories above it, in the same format, as if a single one had set them. Which directories they are from isn't said.
4. The dialog of a directory doesn't show the keywords of its files. Those are in the dialog of each file.
5. Saving checks the parts that were changed, says what is wrong at the part it is in, and changes nothing else in the `.keywords.json`: its comments and layout stay. If there is no file yet, one is made. The dialog closes once everything is saved. If two people save the same part, the later one counts.
6. If the `.keywords.json` isn't valid, nothing in it counts. The dialog says so, and what is wrong in a part that it shows can be put right there. If it isn't JSON at all, or of a later version, only an admin can put it right, [as text](#the-file-as-text).
7. **Usable keywords** at the end (Alt+U) lists, once it is opened, the keywords that the files of the directory can use, or that this file can: each as it is written (in [angle brackets](../usage/references.md#angle-brackets) where it only counts in them, which is said too), what it is shown as if the file says nothing else (a card, a link or in place, with its title if it has one), and its entry. They are in folds by the directory their entry is in, one inside the other, each with how many there are in it; directories with nothing but another one in them share a fold (`projects/2026`). Up to 20 keywords, all folds are open at first. Pointing at an entry shows [the card](../usage/references.md#the-card) of a reference to it, if it is one that has a card. It is what is saved, not what is being typed. As with the [suggestions](../usage/references.md#suggestions), only keywords of entries that you can find in the listings are there, and none that [two entries have](#the-same-keyword-twice). At most 1,000 are listed. A file that isn't Markdown can't use any, and has no such list.
8. **Edit as text** (or **View as text**) at the bottom opens [the file as text](#the-file-as-text). If something in the dialog isn't saved, it asks first.

Who has the button is up to the [permissions](permissions.md#what-they-mean): with `keywordsAllow` everything can be changed, with `keywordsReadonly` the dialog opens without Save and its text can't be changed, and for everyone else there is no button. An earlier state has none either. This is only about the dialog and the page below. Whoever can read an entry can use and see its keywords in files, whatever these lists say.

### The file as text

`?keywords` after the address of a directory or file is a page with what is written about its keywords, in one editor, like that of the [configuration](configuration.md): with Save, Reset, and the JSON description below.

1. **Of a directory**, it is the whole `.keywords.json`, with the keywords of its files in `files`. **Of a file**, it is its entry in that of its directory, without the name: `{ "keywords": [{ "name": "johndoe" }] }`.
2. **Files that a user can't see**, or whose keywords they can't open, aren't in it, and stay as they are when it is saved. Whoever may only see the keywords of the directory sees those of its files that they may see too.
3. Saving checks all of it, as the dialog does with its parts, and saves it as it is written, comments included. An entry in `files` has to be of a file that is there, unless it was in it before. One without keywords may stay, but for that of a file on its own page, which goes with its last keyword.
4. **If the saved file isn't valid**, that of a directory is only shown to admins, who are told what is wrong and can put it right: what in it others may see can't be told for sure. Everyone else is told so, and can still put right their own parts in the dialog. On the page of a file, its entry is shown to whoever may see it, as long as the rest can be read.

Who may open and save it is as for the dialog. It isn't there in an earlier state.

## Giving an entry keywords

`keywords` is a list, of a directory or of a file. An entry may have several. That of `/people/john.md`, for example:

```jsonc
[{ "name": "@johndoe", "title": "John Doe" }, { "name": "@jd", "type": "link" }]
```

| Property | Value | Where it isn't written |
|---|---|---|
| `name` | The keyword, without the prefix of [`default`](#what-keywords-have-in-common) | Needed |
| `inherit` | `false` leaves out everything `default` sets, the prefix included | `true` |
| `type` | How it is [shown](../usage/references.md#the-three-types): `"default"` (a card), `"link"` or `"inplace"` | `"default"` |
| `title` | The text it is shown as, or `null` for the keyword as it is written in the file. Does nothing for `inplace` | `null` |
| `includeWhitespace` | `false` takes away the spaces directly before and after it, on its line, when it is shown | `true` |
| `requireExplicitTag` | `true`: it only counts in [angle brackets](../usage/references.md#angle-brackets) (`<@johndoe>`) | `false` |
| `color` | Its color everywhere, `"#rrggbb"`: short for `editorColor`, `previewColor` and `inplaceColor` with the same value. Where one of them is written too, that one counts for its place | As for these three |
| `editorColor` | Its color in the editors, `"#rrggbb"` | Green |
| `previewColor` | Its color where the file is shown rendered, `"#rrggbb"`, or `null` for that of the text around it (of a link, for `link`). Does nothing for `inplace` | `null` |
| `inplaceColor` | For `inplace`: the color of the text that is [put in its place](../usage/references.md#in-place), `"#rrggbb"`, or `null` for that of the text around it. Links and highlighted code in it keep their own | `null` |

Every keyword is an object with at least a `name`; there is no shorter way to write one, so `"keywords": ["@johndoe"]` is an error. What several have in common is written once, in [`default`](#what-keywords-have-in-common).

A keyword with everything that can be set, each at a value other than the usual:

```jsonc
{
    "name": "@johndoe",
    "inherit": false,            // nothing of default counts for it, so its name is exactly "@johndoe"
    "type": "link",              // a blue link instead of a card
    "title": "John Doe",         // "Ask <@johndoe>" is shown as "Ask John Doe"
    "includeWhitespace": false,  // "a <@johndoe> b" is shown as "aJohn Doeb"
    "requireExplicitTag": true,  // only <@johndoe> counts, and @johndoe stays ordinary text
    "color": "#c2185b",          // in the editors, and in the rendered file but for the next line
    "previewColor": "#1a7f37",   // in the rendered file
    "inplaceColor": null         // where a file asks for @johndoe:inplace
}
```

A file can still choose another type for one place (`@johndoe:inplace`), and another text (`[he](@johndoe)`). Apart from `name` and `inherit`, all of these can also be set in `default`. The [definition of a list](lists.md#how-a-reference-is-shown) has some of them too, for the references in a field.

Colors are made lighter or darker where a [theme](../usage/browsing.md#themes) needs it to stay readable, just as much as is needed (a contrast of 4.5 to 1 with what is behind it, as [WCAG](https://www.w3.org/TR/WCAG22/#contrast-minimum) asks for); the hue stays. What a keyword puts [in place](../usage/references.md#in-place) is a part of the text around it, and has the color of that, unless `inplaceColor` gives it one. A keyword that only leads to where a [password](passwords.md) is asked for is shown without its color, as without its title.

### Names

A keyword, its prefix included:

1. is at most 255 characters long, without whitespace, control or invisible characters;
2. has none of `/` `\` `*` `:` `|` `[` `]` `(` `)` `<` `>` `#` `$` and no backtick.

`#` and `$` start [what is meant of the entry](../usage/references.md#a-field-of-the-entry) (`@johndoe#phone`, `@johndoe$title`), so there is no keyword `C#`: `Csharp`, or `csharp` with the title "C#", does the same. Until December 2026 they were allowed. A `.keywords.json` that still has such a name isn't valid, so [nothing in it counts](#the-keywords-button) until it is changed; the dialog says so.

A prefix and a name are checked on their own when they are saved, and together where they are used: one that breaks a rule only together with its prefix doesn't count. Case matters: `Go` isn't `go`, so that a keyword can be told from an ordinary word. One that ends with punctuation (`Yahoo!`) only counts in [angle brackets](../usage/references.md#angle-brackets), as [punctuation at the end](../usage/references.md#how-a-reference-is-written) isn't a part of a reference otherwise. There is no `/` in a keyword, so it is never mistaken for a path, which always has one.

One entry can't have the same keyword twice. Two entries can: see [The same keyword twice](#the-same-keyword-twice).

## Using keywords

A file can only use the keywords its directory takes in, so that nobody can make a common word a keyword in everyone's files. `includeFrom` says from which directories:

```jsonc
// In /projects/.keywords.json
"includeFrom": [
    { "path": "." },                          // this directory
    { "path": "/people", "recursive": true }  // everything below /people
]
```

| Property | Value | Where it isn't written |
|---|---|---|
| `path` | A directory: from the root (`/people`), or from the directory it is set in (`.`, `./terms`, `../people`), never above the root | Needed |
| `recursive` | Whether the keywords of everything below it count too | `false` |

- A directory gives its own keywords and those of the files and directories directly in it; with `recursive`, also those of everything below.
- `includeFrom` applies to the files in the directory **and below**, until a directory below sets its own, which then counts alone: the lists aren't put together. `null` is "as the directory above", and `[]` is no keywords at all.
- Where no directory up to the root sets it, a file uses the keywords of its own directory, as with `[{ "path": "." }]`.
- Saving refuses a directory that whoever saves may not open, or that isn't there, and says the same for both. Only what is new in the list is looked at, so that what someone else set keeps nobody from saving the rest. A directory that goes away later, or that is set on the server by hand and isn't there, gives nothing and is no error.
- [Redirects](../preferences/redirects.md) aren't followed. At most 100 directories are listed.

[Paths](../usage/references.md#paths) in files need none of this: they always work.

### The same keyword twice

If two entries a file takes keywords from have the same keyword, it isn't decided which one is meant: the file shows the keyword as it is written, in red, until one of them is renamed or left out of `includeFrom`. Only entries the reader may read count, so another reader, who may read just one of them, sees that one. Saving keywords doesn't look for this, as it could tell of entries that the user may not see.

## What keywords have in common

`default` of a directory sets what the keywords of the entries in it have where they don't say so themselves. Everything in it is optional:

```jsonc
// In /people/.keywords.json
"default": { "namePrefix": "@", "type": "link" }
```

| Property | Value | Where it isn't written |
|---|---|---|
| `recursive` | `false`: only for the files and directories directly in this one. `true`: for everything below it | `false` |
| `namePrefix` | Put before every `name`: with `"@"`, the name `johndoe` is the keyword `@johndoe` | `""` |
| `type`, `includeWhitespace`, `requireExplicitTag`, `color`, `editorColor`, `previewColor`, `inplaceColor`, `title` | As [for a keyword](#giving-an-entry-keywords) | As there |

It is about what is **in** the directory: the directory's own `keywords` aren't changed by its own `default`, only by those above it.

Where several directories on the way to an entry have a `default` that reaches it:

- **Prefixes are put together**, from the outermost directory in.
- **Anything else** is that of the nearest directory that sets it. A `color` sets both colors there, so it counts before an `editorColor` further out.

Nothing has to be written into the directories below for this. For example:

| Directory | Sets | Keyword |
|---|---|---|
| `/family` | `"default": { "recursive": true, "namePrefix": "john." }` | |
| `/family/relatives` | `"default": { "namePrefix": "doe." }` | |
| `/family/relatives/pets` | `"keywords": [{ "name": "something" }]` | `john.doe.something` |

## Copying, moving, archiving

- A keyword is kept when its entry is renamed or moved, also by someone who may not see the keywords. It goes into the `.keywords.json` of the new place, which is made if there is none. (What applies from the directories above is then that of the new place: the prefix may be another.)
- A copy has no keywords, as they would be there twice. The exception is what is further inside an [archived directory](archived-directories.md): its archive is copied as it is, so those keywords are there twice once the copy is unzipped.
- `default` and `includeFrom` of a directory go along when an admin copies or moves it. When someone else does, they stay behind, as its configuration does.
- `.keywords.json` is never listed, and can't be opened or created by any other means than [its page](#the-file-as-text) and the dialog. A [download](../usage/viewing-and-editing.md#downloading) has what the user may see of it, if they want that. An archive that is uploaded and unzipped [brings them in](../usage/organizing.md#what-an-archive-says-about-its-directories) for who may change the keywords there, and nothing of them for anyone else. `includeFrom` comes in as it is written: a directory that isn't there is no error then.
- The keywords of an [archived directory](archived-directories.md) and of the files directly in it count while it is zipped, as its `.keywords.json` is next to its archive. Those further inside count once it is unzipped. Showing a file never unzips anything: what it mentions in a zipped directory is shown as a link, with the keyword as it is written instead of its `title`.
- A `.keywords.json` changed on the server by hand counts once the app has found it (see [Background jobs](jobs.md)). One that isn't valid sets nothing, and closes nothing. The dialog shows what is wrong, and can fix it as long as the file can be read as JSON.

## Installations from before there was a `.keywords.json`

Keywords used to be in the [configuration](configuration.md), as `useKeywordsFrom`, `keywordDefault` and `keywords`. When the app starts, it moves them into a `.keywords.json` (see [Versions and migrations](configuration.md#versions-and-migrations)), with their comments. A directory in which nothing is set gets none. Whoever could open or change the configuration can do the same with the keywords, as the `config` lists of the permissions are copied to the `keywords` lists once.

If a `.config.json` of that time comes back later (from a backup, say) and sets anything about keywords, that counts, and replaces the `.keywords.json` next to it.
