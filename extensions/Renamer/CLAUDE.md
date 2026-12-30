# Renamer

Cove extension `com.alextomas955.renamer`. It renames and optionally relocates library files from
metadata templates, offers a dry run before a rename, and keeps Cove's database authoritative.
**Rename all files** and auto-rename can run without a preview. If everything else is cut,
dry-run-then-rename that never loses track of a file must still work.

The repo-root `CLAUDE.md` rules apply here. This file adds only what is specific to Renamer.

## Facts the code does not show

- Cove has no core rename service. `POST /api/files/move` changes the folder and keeps the
  basename, so Renamer does the disk rename itself.
- The backend is one rich capability layered by domain: `Engine/`, `Planner/`, `Execution/` beside
  `Api/`, `Contracts/`, `Options/`. Keep that layering. Do not split it into per-verb folders.
- UI slices: `settings/` (with the dry-run modal nested at `settings/dry-run/`) and
  `rename-action/`. Extension-local shared code is `common/`.
- The settings panel loads and saves through `GET`/`PUT /options`, never through Cove's extension
  data store. The backend owns the defaults, the stored PascalCase spelling and the one-time
  conversions; `settings/options.ts` derives its types from the generated `wire/` and holds
  only what the panel decides for itself.

## Where comments are needed

The safety invariants: TOCTOU windows, copy-verify-delete across volumes, MAX_PATH re-anchoring,
the single-writer revert log, and the destination routing precedence documented on
`DestinationResolver`.
