---
paths:
  - "**/*.ts"
  - "**/*.tsx"
---

# TypeScript and React

Read `website/docs/contributing/authoring-patterns.md` before you add or move a file, a hook, a store,
a request, a form or a dialog. It has the folders, the file-name suffixes, the wire contract and the
frontend rules. This file has only what that page does not.

## Host contract

- A Cove UI slot passes its context as top-level props (`props.studio`), not `props.context.*`.
- The component name in the C# UI manifest and the key in the `components` map of the bundle entry's
  default export must match exactly. On a mismatch Cove renders an empty component and no error.
- `actionType: "context-menu"` does nothing and reports nothing. `OverrideComponent` works only for
  the targets Cove renders, such as `entity.media` and `video.engine`. Any other target is ignored.
- Cove draws the icon of a tab in the video detail rail.
- Before you replace a field from `shared/ui-shared/src/fields.tsx` with the host's, read the header of
  that file. It says what the host's fields do not do.

## Host runtime types

- Cove publishes no types for `@cove/runtime/components` and `@cove/runtime/api`.
  In a UI package, `npm run generate:host-types` emits them from a Cove checkout into the gitignored
  `.host-types/`. At the root, run `node scripts/generate-host-types.mjs`.
  `typecheck` runs it first, and fails when neither `COVE_REPO` nor `../cove` holds a checkout.
- Do not point a tsconfig at Cove's source instead. Its `.ts` files then join this program, and this
  repo's `noUnusedLocals` and `verbatimModuleSyntax` report inside them. `skipLibCheck` covers a
  `.d.ts`.

## Types tell the truth

- Do not widen a type, assert with `as`, add a non-null `!`, or disable a rule to make a build pass.
  Where a generated type contradicts the code, the code is wrong, or the server is.
- `errorText` gives the status and the server's text. Put it after a sentence of your own.
