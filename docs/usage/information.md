# Information about an entry

The icon of a file with a question mark in the toolbar of every file and directory (or F1, also while writing) opens a dialog that says what there is to know about it; F1 or Escape closes it. It is there for everyone who may open the entry, but not in an earlier state, which has no times and sizes of its own.

## A file

- Its name, its path, and what kind of file it is.
- Its size, and when it was last changed and made. When it was made is only there where it is known: on Linux, saving a file puts a new one in its place, so there it is left out; so it is in an [archived directory](../administration/archived-directories.md), whose files are made anew when it is unzipped.
- For a text file: its lines, words and characters, unless it is too large to be shown. For a Markdown file also about how long it takes to read, at 200 words a minute, counting the words that are shown rather than the markup.
- For an image: its width and height, as it is shown (a photo that the camera turned is upright).

The numbers are those of the file as it is saved.

## A directory

- Its name and path, and when it was last changed and made (as for a file, where it is known).
- How many directories and files are in it, and in all of it with what is further down.
- **How large it is**, with everything in it.
- **What takes up the room:** what is directly in it, the largest first, each with its size and a bar for its share. A directory among them can be clicked, which shows the same for that one, in the same dialog.

### What counts

Only what the user finds by going through the listings and may open. What is left out isn't mentioned, neither how much it is nor that there is any: the dialog of every directory says "Only counts what you can open", whether something was left out or not. So two users can see different sizes for the same directory. Admins see everything that no [password](../administration/passwords.md) locks.

An [archived directory](../administration/archived-directories.md) that is zipped counts with the size of its archive, and is not unzipped for it. The history, configurations and the app's own data don't count.

### Kept, not counted each time

Adding up a large directory from the disk takes long, so the sizes of the files are kept in memory and only added up when someone asks:

- They are read in the background after the app starts. Until that is done, the dialog says that it is still counting.
- Whatever the app changes (a file saved, uploaded, copied, moved, deleted) changes the kept sizes at once: a file that grew by 10 KiB adds 10 KiB to every directory above it.
- What is changed on the disk by hand is found by a [background job](../administration/jobs.md), which reads all of them again once a day.
