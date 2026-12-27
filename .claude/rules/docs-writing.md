---
paths:
  - "website/docs/**"
  - "website/src/pages/**"
  - "extensions/*/docs/**"
  - "**/README.md"
  - "**/CHANGELOG.md"
---

# Writing documentation

Read `website/docs/contributing/writing-docs.md` before you change a page. It has the page types, how
to write a step or a warning, the one word for each thing, the picture and animation settings, and the
Markdown rules. This file has only what that page does not.

## What goes in

- Copy the page set of `extensions/Renamer/docs/`.
- Before you add a paragraph to a how-to, ask whether most readers need it. If not, put it on the
  troubleshooting or reference page and link to it. The rare cases live there so the guides stay short.
- A setting gets one table row: the label as shown, one sentence, the default, the valid values.
- Keep one full explanation of a thing and link to it.
- Change only the pages whose claims or instructions changed. A refactor or a test change needs no
  user documentation and no changelog entry.

## Style

- Second person, active voice, present tense. Sentence-case headings.
- A task heading starts with the plain verb: "Add a studio rule", not "Adding a studio rule".
- Use a before-and-after tree for anything that moves files.
- At most one admonition per section, and never two in a row.
- No preamble about the page, no list of what it skips, no closing summary.

## Accuracy

- Check every claim against the code or the running app. Read a UI label from the component source,
  never from memory.
- A documented setting that the code ignores is a defect. Describe what the code does and report it.
- Never fake a UI state with DOM edits. If you cannot reach the state, leave the image out.
- Do not commit a capture script.

## README and changelog

- The GitHub README is a short entry point: what it is, how to install, a link to the site, then how to
  build and release. The user guide lives on the site.
- `website/docs/contributing/releasing.md` has the changelog rules.
