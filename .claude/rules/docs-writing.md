---
paths:
  - "website/docs/**"
  - "website/src/pages/**"
  - "extensions/*/docs/**"
  - "**/README.md"
  - "**/CHANGELOG.md"
---

# Writing documentation

Read `website/docs/contributing/writing-docs.md` before you change a page. It has every rule for the
text, the pictures and the Markdown. `website/docs/contributing/releasing.md` has the changelog rules.

For an agent, also:

- Read a UI label from the component source, never from memory.
- Never fake a UI state with DOM edits. If you cannot reach the state, leave the image out.
- When a UI change alters a screen, capture its pictures again in the same change.
- Do not commit a capture script.
