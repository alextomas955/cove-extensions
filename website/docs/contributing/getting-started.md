---
sidebar_position: 1
---

# Get a first build

This page takes a fresh clone to one build that you have checked.

## Prerequisites

- **The .NET SDK.** `global.json` at the repo root names the version and how much newer an installed
  SDK can be. Without a match, the first `dotnet` command fails.
- **Node.js and npm.** The root `package.json` has the minimum version in `engines.node` and the exact
  version in `volta.node`. Volta switches to it for you.
- **Git.**
- **A Cove checkout beside this repo.** The C# tests and the UI typecheck need it.

You need Docker only for the end-to-end suite. See [Testing](./testing#run-the-end-to-end-suite).

## Check out Cove

From the repo root, clone Cove at the version the extension declares as `minCoveVersion` in its
`extension.json`:

```sh
git clone --branch v<minCoveVersion> https://github.com/yourcove/cove ../cove
cd ../cove/ui
npm ci
npm run generate:extension-runtime
```

To keep the checkout somewhere else, set `COVE_REPO` to its path.
[Configuration reference](./configuration#cove-source-selection) has the full rules.

Without a checkout, the solution build, the C# tests and `npm run verify` stop with an error. You can
still build one extension's own project:

```sh
dotnet build extensions/Renamer/src/Renamer/Renamer.csproj
```

## Build the monorepo

1. From the repo root, build the C# side:

   ```sh
   dotnet build CoveExtensions.slnx
   ```

2. Install the root tooling and generate the wire types. They are gitignored, so a fresh clone has
   none:

   ```sh
   npm ci
   npm run generate:wire
   ```

3. Install the UI's packages. Each UI has its own lockfile, so the root install does not reach it:

   ```sh
   cd extensions/Renamer/src/Renamer.Ui
   npm ci
   ```

4. In the same directory, check the UI:

   ```sh
   npm run verify
   ```

## Confirm the build

- `dotnet build` ends with `Build succeeded`. Warnings are errors here, so there are none.
- The build output has a line that starts with `Cove: mode=source` and names your checkout.
- `npm run generate:wire` names one file for each extension that has a UI.
- `npm run verify` ends with the Vitest summary and no failed test.

## Next steps

- [Development](./development): the daily loop and the checks that block a merge.
- [Testing](./testing): the test tiers and how to run each one.
- [Extension authoring patterns](./authoring-patterns): the rules a new module follows.
- [`CONTRIBUTING.md`](https://github.com/alextomas955/cove-extensions/blob/main/CONTRIBUTING.md): the
  steps to add an extension.
