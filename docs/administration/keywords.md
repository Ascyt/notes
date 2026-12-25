# Keywords

A keyword is a name for a directory or file that a Markdown file can mention it by: with the keyword `@johndoe` on `people/john.md`, every "@johndoe" in another file shows what is in `john.md`, links to it, or is replaced by it. How files are written with them is in [References in files](../usage/references.md); this page is about setting them up, in the [configuration](configuration.md).

Three settings belong to them. A new `.config.json` has all three, as they are here:

```jsonc
"useKeywordsFrom": null, // where the keywords that the files of this directory can use come from
"keywordDefault": null,  // what the keywords in this directory have in common
"keywords": [],          // the keywords of this directory itself
```

They are settings of the configuration, not [options](../preferences.md): a file shows the same to everyone who may read what it mentions, so users can't set them otherwise for themselves.

## Giving an entry keywords

`keywords` is a list, of a directory (in its `.config.json`) or of a file (in its entry in `files`). An entry may have several.

```jsonc
// In the configuration of /people
"files": [
    { "name": "john.md", "keywords": [{ "name": "@johndoe", "title": "John Doe" }, { "name": "@jd", "type": "link" }] }
]
```

| Property | Value | Where it isn't written |
|---|---|---|
| `name` | The keyword, without the prefix of [`keywordDefault`](#what-keywords-have-in-common) | Needed |
| `inherit` | `false` leaves out everything `keywordDefault` sets, the prefix included | `true` |
| `type` | How it is [shown](../usage/references.md#the-three-types): `"default"` (a card), `"link"` or `"inplace"` | `"default"` |
| `title` | The text it is shown as, or `null` for the keyword as it is written in the file. Does nothing for `inplace` | `null` |
| `includeWhitespace` | `false` takes away the spaces directly before and after it, on its line, when it is shown | `true` |
| `requireExplicitTag` | `true`: it only counts in [angle brackets](../usage/references.md#angle-brackets) (`<@johndoe>`) | `false` |
| `editorColor` | Its color in the editors, `"#rrggbb"` | Green |
| `previewColor` | Its color where the file is shown rendered, `"#rrggbb"`, or `null` for that of the text around it (of a link, for `link`) | `null` |

Every keyword is an object with at least a `name`; there is no shorter way to write one, so `"keywords": ["@johndoe"]` is an error. What several have in common is written once, in [`keywordDefault`](#what-keywords-have-in-common).

A keyword with everything that can be set, each at a value other than the usual:

```jsonc
{
    "name": "@johndoe",
    "inherit": false,            // nothing of keywordDefault counts for it, so its name is exactly "@johndoe"
    "type": "link",              // a blue link instead of a card
    "title": "John Doe",         // "Ask <@johndoe>" is shown as "Ask John Doe"
    "includeWhitespace": false,  // "a <@johndoe> b" is shown as "aJohn Doeb"
    "requireExplicitTag": true,  // only <@johndoe> counts, and @johndoe stays ordinary text
    "editorColor": "#c2185b",    // in the editors
    "previewColor": "#c2185b"    // in the rendered file
}
```

A file can still choose another type for one place (`@johndoe:inplace`), and another text (`[he](@johndoe)`). Apart from `name` and `inherit`, all of these can also be set in `keywordDefault`. The [definition of a list](lists.md#how-a-reference-is-shown) has some of them too, for the references in a field.

Colors are made lighter or darker where a [theme](../usage/browsing.md#themes) needs it to stay readable; the hue stays.

### Names

A keyword, its prefix included:

1. is at most 255 characters long, without whitespace, control or invisible characters;
2. has none of `/` `\` `*` `:` `|` `[` `]` `(` `)` `<` `>` and no backtick;
3. doesn't start with `$`.

A prefix and a name are checked on their own when they are saved, and together where they are used: one that breaks a rule only together with its prefix doesn't count. Case matters: `Go` isn't `go`, so that a keyword can be told from an ordinary word. One that ends with punctuation (`Yahoo!`) only counts in [angle brackets](../usage/references.md#angle-brackets), as [punctuation at the end](../usage/references.md#how-a-reference-is-written) isn't a part of a reference otherwise. There is no `/` in a keyword, so it is never mistaken for a path, which always has one.

One entry can't have the same keyword twice. Two entries can: see [The same keyword twice](#the-same-keyword-twice).

### The keywords button

The hash in the toolbar of every directory and file (`fa-solid fa-hashtag`, `k`) opens a dialog with the keywords of the entry, so that they can be set without going through its configuration. It is green if the entry has keywords of its own, and gray otherwise.

- The dialog has an editor with only the `keywords` list of the entry, in the same format as above. It is the editor of the option `editor`, so the simple one on phones.
- Below it is each keyword as it is written in a file, with the prefix of [`keywordDefault`](#what-keywords-have-in-common): `johndoe` in the list is shown as `@johndoe` where the directory sets `"namePrefix": "@"`. It follows what is typed.
- Saving checks the list as saving the configuration does, and changes nothing else in the `.config.json`: its comments and layout stay. If there is none yet, one is made, as when an entry with keywords [is moved](#copying-moving-archiving) there.
- Whoever may open the [configuration](permissions.md#what-they-mean) of the entry has the button. Whoever may not change it sees the list read-only. An earlier state has no button.

## Using keywords

A file can only use the keywords its directory takes in, so that nobody can make a common word a keyword in everyone's files. `useKeywordsFrom` says from which directories:

```jsonc
// In the configuration of /projects
"useKeywordsFrom": [
    { "path": "." },                          // this directory
    { "path": "/people", "recursive": true }  // everything below /people
]
```

| Property | Value | Where it isn't written |
|---|---|---|
| `path` | A directory: from the root (`/people`), or from the directory of this configuration (`.`, `./terms`, `../people`), never above the root | Needed |
| `recursive` | Whether the keywords of everything below it count too | `false` |

- A directory gives its own keywords and those of the files and directories directly in it; with `recursive`, also those of everything below.
- `useKeywordsFrom` applies to the files in the directory **and below**, until a directory below sets its own, which then counts alone: the lists aren't put together. `null` is "as the directory above", and `[]` is no keywords at all.
- Where no directory up to the root sets it, a file uses the keywords of its own directory, as with `[{ "path": "." }]`.
- Saving refuses a directory that whoever saves may not open, or that isn't there, and says the same for both. Only what is new in the list is looked at, so that what someone else set keeps nobody from saving the rest. A directory that goes away later, or that is set on the server by hand and isn't there, gives nothing and is no error.
- [Redirects](../preferences/redirects.md) aren't followed. At most 100 directories are listed.

[Paths](../usage/references.md#paths) in files need none of this: they always work.

### The same keyword twice

If two entries a file takes keywords from have the same keyword, it isn't decided which one is meant: the file shows the keyword as it is written, in red, until one of them is renamed or left out of `useKeywordsFrom`. Only entries the reader may read count, so another reader, who may read just one of them, sees that one. Saving a configuration doesn't look for this, as it could tell of entries that the user may not see.

## What keywords have in common

`keywordDefault` of a directory sets what the keywords of the entries in it have where they don't say so themselves. Everything in it is optional:

```jsonc
// In the configuration of /people
"keywordDefault": { "namePrefix": "@", "type": "link" }
```

| Property | Value | Where it isn't written |
|---|---|---|
| `recursive` | `false`: only for the files and directories directly in this one. `true`: for everything below it | `false` |
| `namePrefix` | Put before every `name`: with `"@"`, the name `johndoe` is the keyword `@johndoe` | `""` |
| `type`, `includeWhitespace`, `requireExplicitTag`, `editorColor`, `previewColor`, `title` | As [for a keyword](#giving-an-entry-keywords) | As there |

It is about what is **in** the directory: the directory's own `keywords` aren't changed by its own `keywordDefault`, only by those above it.

Where several directories on the way to an entry have a `keywordDefault` that reaches it:

- **Prefixes are put together**, from the outermost directory in.
- **Anything else** is that of the nearest directory that sets it.

Nothing has to be written into the directories below for this. For example:

| Directory | Sets | Keyword |
|---|---|---|
| `/family` | `"keywordDefault": { "recursive": true, "namePrefix": "john." }` | |
| `/family/relatives` | `"keywordDefault": { "namePrefix": "doe." }` | |
| `/family/relatives/pets` | `"keywords": [{ "name": "something" }]` | `john.doe.something` |

### The empty lists

So that a file's entry says that it can have keywords, the app writes `"keywords": []` into the entries of the files a `keywordDefault` reaches, when it is saved, when a file is added, and when a directory is moved to where another one reaches it. When it no longer reaches them, empty lists are taken out again; a list with keywords or a comment in it always stays. This only touches a `.config.json` that is there already: none is created for it, as a new one would set other things for its directory too (`gitignore`, for instance). It is the app's doing, so it needs no permission for the configurations below. Those inside a zipped [archived directory](archived-directories.md) are in its archive, and follow when they are next saved.

## Copying, moving, archiving

- A keyword is kept when its entry is renamed or moved, also by someone who may not see the configuration it is in. If the new place has no configuration to put it in, it gets one. (What applies from the directories above is then that of the new place: the prefix may be another.)
- A copy has no keywords, as they would be there twice. The exception is what is further inside an [archived directory](archived-directories.md): its archive is copied as it is, so those keywords are there twice once the copy is unzipped.
- The keywords of an [archived directory](archived-directories.md) and of the files directly in it count while it is zipped, as its configuration is next to its archive. Those further inside count once it is unzipped. Showing a file never unzips anything: what it mentions in a zipped directory is shown as a link, with the keyword as it is written instead of its `title`.
- A configuration changed on the server by hand counts once the app has found it (see [Background jobs](jobs.md)).
