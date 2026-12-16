# Building a feature

The order in which a long feature is built: one that needs decisions, touches several parts of the app, or takes more than one sitting. A small change doesn't need all of this, but still follows the [principles](principles.md). What is learned in a later step may lead back to an earlier one; the specification is then changed first, and the code after it.

## 1. Look at what is there

- The [principles](principles.md), the documents of the parts the feature touches, and the [security specification](security-specification.md).
- The code of those parts, and of the existing feature that is most like the new one.
- What could already do it: something in the app, in ASP.NET, or in an existing library ([principle 23](principles.md#23-few-dependencies)).
- [Not implemented yet](not-implemented.md), for known gaps in the same place.

## 2. Design it, and settle the open questions

Start with the problem: who needs the feature, for what, and what is left out on purpose. Then go through what is easily forgotten:

- **Access:** who may see it, use it and change it, and what everyone else is told.
- **Other features:** what it means for the history, archived directories, bridges, redirects, the live connection, and sites that use the library.
- **Edge cases:** two users at once, a restart or a full disk in the middle, very large or invalid input, a permission that changes meanwhile.
- **The interface:** phones, the keyboard, every theme, and what is shown while it runs or when it can't be used.
- **What is stored:** where, in which format, and what happens to existing installations.

Open questions are asked, not settled silently: each with an example of where it matters, the options, and a suggestion. Where a question can't be answered by thinking (whether a library can do it, how slow something is), a small throwaway experiment answers it before the specification relies on it.

## 3. Write the specification

The documents are written as if the feature were there: how it is used, how it is set up, and the rules behind it, with who may do what in the security specification. Decisions that could have gone another way get their reason, so that they aren't reopened later. What isn't built yet is listed in [Not implemented yet](not-implemented.md).

The specification is agreed on before code is written: changing a sentence is cheap, changing the code is not.

## 4. Plan the code

- Which parts change, which are new, and where they go.
- What is annoying: what needs a lot of change, what is risky, and what the existing code makes hard. If one detail of the specification causes most of the work, it is worth asking whether a simpler one would do.
- The steps, each small enough to be checked on its own and leaving the app working. The riskiest comes early, so that a wrong assumption shows before much is built on it.
- How each step is tested.

## 5. Refactor first

Code that is in the way is changed before the feature is added, so that the feature fits in rather than being worked around it. The app behaves the same afterwards: the existing tests still pass, and where the code has none, they are written first. Refactoring is kept apart from the feature, so that each can be reviewed alone, and is limited to what the feature needs; anything else that is found is noted for later.

## 6. Build it step by step

For each step of the plan:

1. Write the code and its [tests](tests.md), including those of what must be refused.
2. Run the tests the step touches.
3. Try it in the browser, also at phone width, with the keyboard, and as a user who may not do it.
4. Update the documents where something turned out differently, and remove what now works from [Not implemented yet](not-implemented.md).

If a step shows that the plan or the specification is wrong, that is sorted out before the next one.

## 7. Finish it

- Read the whole change once more, as someone who didn't write it: leftovers, duplication, names, files that grew too long.
- Go through the specification sentence by sentence and compare it with the app. Whatever doesn't match is fixed, or listed in [Not implemented yet](not-implemented.md).
- Check the security specification against the tests: every rule of the feature has one.
- Run all tests, which also takes the [screenshots](tests.md#screenshots) again. A new main view gets one.
- Try it with the data of an existing installation, if a stored format changed.
- Sum up what is worth knowing: how it fits in, how it performs, what happens when requests run at the same time, and which parts are still weak.
