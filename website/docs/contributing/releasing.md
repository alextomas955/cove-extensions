---
sidebar_position: 9
---

# Releasing

A maintainer releases one extension at a time, by pushing a tag. Nothing here happens by itself.

## Release an extension

Do steps 1 to 3 in one pull request.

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

3. Merge the pull request.
4. Tag the merge commit on `main` and push the tag. The tag is the `tagPrefix` from
   `extensions/catalog.json`, then `v` and the version, such as `renamer/v0.6.0`.
5. When the workflow is done, check that the ZIP downloads from the GitHub release.
6. [Open the registry pull request](#open-the-registry-pull-request). Do this last, because the registry
   downloads the ZIP to compute its checksum.

Before it builds anything, the workflow checks that the tag matches one `tagPrefix`, that
`extension.json` has the tag's version, and that the changelog has a section for it that starts with a
paragraph.

## What the workflow does

`.github/workflows/release.yml` runs the checks of a pull request, but builds only the tagged extension.
Then it attaches the ZIP to a new GitHub release. The text of the release is the version's section of the
changelog. The summary of the run shows the extension's file for the registry.

- The ZIP holds exactly the files that `artifacts` lists in the catalog entry. A listed file that the
  build did not produce stops the release. The log names every file that ships.
- A new extension needs no change to the workflow.

## Write the changelog entry

Write the entry when you prepare the release. A pull request that changes an extension does not edit its
`CHANGELOG.md`.

`CHANGELOG.md` has one heading per version, newest first. Start each entry with one to three short
paragraphs. The registry gets everything above the first bullet or subheading, as plain text. Use
only bold and code there, because links and italics are not converted.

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

## Open the registry pull request

Work in a fork of [the registry](https://github.com/yourcove/officialextensionregistry), on a branch from
its current `main`. Save the JSON from the summary of the release run as `extensions/<id>.json`. It is the
registry's current file with a row for the new version, or a new file for a first release.

On the tagged commit, this command prints the same JSON:

```sh
node scripts/ci-catalog.mjs registry-file refs/tags/<tag>
```

Then run the registry's own script, on Linux or in WSL:

```sh
awk "/<<'PY'/{f=1;next} /^ *PY\$/{exit} f" .github/workflows/validate.yml | sed 's/^ \{10\}//' | python3 -
```

Commit everything it changes. The registry's CI cannot push to a fork, so it fails when the output of this
script is not in the pull request.

- The script downloads every ZIP in the registry to compute its checksum, so it takes a while.
- It can also change files of other extensions. Commit those too, or the same check fails.
- Do not add `releasedAt`. The registry sets it at the merge.
