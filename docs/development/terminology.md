# Terminology

What things are called, in the documents, the texts of the app, comments and code.

| Term | What it is |
|---|---|
| **The app** | This project. Not "the notes": "Notes" is only its name for now, so it is written only where the name itself is meant (the title, namespaces, addresses, stored keys). Everything else has to stay true once the app has another name. |
| **Entry** | Anything at a path: a directory or a file of any kind. |
| **Directory** | An entry that holds others. Not "folder", which older code and some names still say. |
| **File** | Mostly a Markdown file, which the app renders and edits. Another kind is named where it matters: a **media file** (image, video, audio), a **text file** (any other text), a **binary file**. |
| **Data directory** | The directory on the server that holds the entries (`Config:Dir`). |
| **Preview** | A Markdown file as it is shown rendered, rather than in an editor. |
| **Editor toolbar** | The row of icons directly above an editor (see [The editor toolbar](../usage/writing-markdown.md#the-editor-toolbar)). "The toolbar" alone is the one of the page, under the breadcrumb. |
| **Peek** | The page of an entry opened over another one, by Shift and a click or a long tap (see [Peek](../usage/browsing.md#peek)). |
| **Reference** | A keyword or a path in a Markdown file that mentions another entry (see [References in files](../usage/references.md)). |
| **Section** | A heading of a Markdown file with what is below it, by its name, or a field by its name (see [Sections](../usage/viewing-and-editing.md#sections)). |
| **Field** | A named value in a Markdown file, written `name:: value` (see [Fields](../usage/fields.md)). What a user types into on a page is a "text field" or "input". |
| **List** | A directory whose Markdown files have the fields its definition says (see [Lists](../usage/lists.md)). A list in a text is a "numbered list", a "bullet list" or a "list in a file" where the two could be mistaken for each other. |
| **Item** | A Markdown file directly in a list. That of a list in a text is a "list item". |
| **Definition** | What a list says about its fields, in its `.listdef.json` (see [The definition of a list](../administration/lists.md)). |
| **Own file** | A file the app keeps in a directory to say something about it, such as `.config.json` (see [The app's own files](own-files.md)). It is no entry. In texts for users it is called by what it is: the configuration, the permissions, the definition. |
| **Keyword** | A name a reference can mention an entry by (see [Keywords](../administration/keywords.md)). |
| **Card** | What opens next to a reference when it is pointed at (see [The card](../usage/references.md#the-card)). |
| **Short name** | The name a [redirect](../preferences/redirects.md) is opened by. Not "keyword". |
