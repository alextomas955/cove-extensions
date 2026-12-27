---
sidebar_position: 9
---

# Releasing

A maintainer releases one extension at a time, by pushing a tag. Nothing here happens by itself.

## Release an extension

Do steps 1 to 4 in one pull request.

1. List what changed since the last release, and
   [write the changelog entry](#write-the-changelog-entry) from it:

   ```sh
   git log <last tag>.. -- extensions/<Name> shared
   ```

2. Set the new `version` in the extension's `extension.json`. If the extension has a UI, set the same
   version in the UI's `package.json`. Run this in the UI directory. It also updates the root lockfile:

   ```sh
   npm version <version> --no-git-tag-version
   ```

3. Add a row for the version at the top of `versions` in the extension's registry file,
   `extensions/<Name>/registry/<id>.json`. See [The registry file](#the-registry-file).
4. Merge the pull request.
5. Tag the merge commit on `main` and push the tag. The tag is the `tagPrefix` from
   `extensions/catalog.json`, then `v` and the version, such as `renamer/v0.6.0`.
6. When the workflow is done, open the row's `downloadUrl` and check that the ZIP downloads.
7. Open a pull request in Cove's extension registry with the extension's registry file.

Do step 7 last. The registry downloads the ZIP to compute its checksum, and refuses the pull request
when the address returns a 404.

The workflow refuses the tag before it builds anything when step 1, 2 or 3 is missing. It checks that
the tag matches one `tagPrefix`, that `extension.json` has the tag's version, that the changelog
has text under a heading for it, and that the first row of the registry file has it too.

## What the workflow does

`.github/workflows/release.yml` runs the checks of a pull request, but builds only the tagged extension.
Then it attaches the ZIP to a new GitHub release. The text of the release is the version's section of the
changelog.

- The ZIP holds exactly the files that `artifacts` lists in the catalog entry. A listed file that the
  build did not produce stops the release. The log names every file that ships.
- A new extension needs no change to the workflow.

## Write the changelog entry

Write the entry when you prepare the release. A pull request that changes an extension does not edit its
`CHANGELOG.md`.

`CHANGELOG.md` has one heading per version, newest first. The registry row has the same news in two or
three sentences.

Write what a user needs to know, not everything the version contains. Leave out refactors, tests,
internal renames, dependency updates and tooling. The git history has them.

These always get a bullet:

- a fix for lost data
- a security fix
- a breaking API change
- a higher minimum Cove version

For the text:

- **Start with what to do before the upgrade** when the version moves files, converts stored settings or
  raises the minimum Cove version.
- **Write one bullet for each thing the user must act on.** Combine several fixes to one feature.
- **Say what changed, why it is better and what it means for the reader.** Do not name files or
  internals.
- **Leave released entries as they are.** An entry says what users got at the time.

## Raise minCoveVersion

Set `minCoveVersion` in the extension's `extension.json`, and nowhere else.
`scripts/validate-extension-repo.mjs` checks that it is not lower than `CoveMinVersion` in
`Directory.Build.props`.

A user below the new minimum loses the whole extension. In the release step, say so in the changelog and
name the Cove feature that needs it.

Each row in the registry file has its own `minCoveVersion`: the minimum of that row's ZIP. Put the new
minimum in the new row, and do not edit an older row. A higher minimum there would lock out users for
whom that ZIP works.

## The registry file

A row in `versions` has `version`, `downloadUrl`, `minCoveVersion` and `changelog`. Copy the shape from
the row below it, or from Renamer's file for a first release.

Leave out what the registry's own CI writes:

- `checksum`, computed from the `downloadUrl`. A checksum written by hand could hide a wrong file.
- `releasedAt`, set when the registry pull request merges.
- `index.json`, which is generated again.
