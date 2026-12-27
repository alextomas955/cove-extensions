# Contributing

The [contributing guides](https://alextomas955.github.io/cove-extensions/contributing/getting-started)
on the docs site have the details. This file has the steps every contributor needs.

## Branch and open a pull request

Branch from `main` and open the pull request against `main`. See
[Branching](https://alextomas955.github.io/cove-extensions/contributing/branching) for what CI runs.
[`.github/PULL_REQUEST_TEMPLATE.md`](.github/PULL_REQUEST_TEMPLATE.md) lists what to check before you
open it.

## Build and test

You need a Cove checkout at `../cove`.
[Get a first build](https://alextomas955.github.io/cove-extensions/contributing/getting-started) has
the clone command. Then, from the repo root:

```sh
dotnet build CoveExtensions.slnx
npm ci
npm run generate:wire
```

Run `generate:wire` before any frontend command. The generated files are gitignored, so a fresh clone
has none.

Check and fix the C# formatting with the scripts, not with `dotnet format`:

```sh
npm run format:cs:check
npm run format:cs
```

[Format and lint](https://alextomas955.github.io/cove-extensions/contributing/development#format-and-lint)
says why. [Testing](https://alextomas955.github.io/cove-extensions/contributing/testing) has the test
commands.

## Add an extension

1. Copy the layout of an existing extension into `extensions/<Name>/`. Use
   [Research After Scan](extensions/ResearchAfterScan) for an extension without a UI, and
   [Renamer](extensions/Renamer) for one with a UI.
2. `src/<Name>/extension.json`: set `id`, `name`, `version`, `minCoveVersion`, `url`, `categories` and
   `entryDll`. `entryDll` must equal the built assembly name. Add `jsBundle` if it has a UI.
3. `CoveExtensions.slnx`: add the extension project and its test project.
4. `extensions/catalog.json`: add an entry. The other entries show the fields. Every other path follows
   from the name and the id, so keep the layout you copied.
5. If it has a UI, give every route a `.WithName()` that starts with the extension's name, and add
   `src/common/lib/wireClient.ts`. The wire generator refuses a UI without that file.
6. `e2e/`: see
   [Add an end-to-end suite](https://alextomas955.github.io/cove-extensions/contributing/authoring-e2e).
7. `extensions/<Name>/`: write `docs/`, `README.md`, `CHANGELOG.md` and `CLAUDE.md`.
8. `website/src/pages/index.tsx`: add a card. Put the card's logo in `website/static/img/`, and add a
   row to the table in the root `README.md`. The site builds the docs section, the menu, the footer
   and the search from the catalog entry.
9. Run `npm install` at the repo root, which adds the new npm workspaces to the lockfile. Then run
   `node scripts/validate-extension-repo.mjs`.

CI builds, tests and releases every catalog entry. A workflow needs an edit only when an extension's
end-to-end suite installs a second extension, as the `e2e` job in `ci.yml` does for Whisparr Sync.

## Follow the extension contract

- Implement `IExtension` from `Cove.Plugins`, normally by subclassing `FullExtensionBase`.
- Add no Cove reference and no `Directory.Build.props` to an extension. The files at the repo root add
  `Cove.Sdk` to every project.
- Never bundle host assemblies (`Cove.Core`, `Cove.Plugins`, `Cove.Sdk`, EF Core, Npgsql, Pgvector). See
  [Host-provided assemblies](https://alextomas955.github.io/cove-extensions/contributing/architecture#host-provided-assemblies).
- Never write to Cove's database directly. Use the host-provided `DbContext` and `SaveChangesAsync`.

[Extension authoring patterns](https://alextomas955.github.io/cove-extensions/contributing/authoring-patterns)
has the rest of the rules.

## Update the docs in the same pull request

A change to settings, options, the public API or what the user sees updates
`extensions/<Name>/docs/` and its `README.md`. No CI job checks this. If a change needs no docs update,
say so in the pull request and tick the box. Do not edit `CHANGELOG.md`. The maintainer writes the entry
when a release is prepared.

## Release

A maintainer releases one extension by pushing a tag. See
[Releasing](https://alextomas955.github.io/cove-extensions/contributing/releasing).

## Report a bug or request a feature

Open an issue with one of the templates under `.github/ISSUE_TEMPLATE/`.

## Report a security issue

Do not open a public issue for a security vulnerability. See [`SECURITY.md`](SECURITY.md).

## License

By contributing, you agree that your contributions will be licensed under this repository's
[AGPL-3.0 license](LICENSE).
