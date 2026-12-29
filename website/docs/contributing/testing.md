---
sidebar_position: 3
---

# Testing

This repo has several test tiers. They run with different tools, from different directories, and prove
different things. This page covers what each one proves, how to run it, what it needs before it runs
at all, and which of them gates a merge.

## The test tiers

| Tier         | What it covers                                                                                                              | Command                              | Directory              |
| ------------ | --------------------------------------------------------------------------------------------------------------------------- | ------------------------------------ | ---------------------- |
| Repo tooling | The first-party Node scripts under `scripts/` that CI depends on                                                            | `npm test`                           | repo root              |
| C#           | An extension's backend, from pure logic up to its endpoints on a real `CoveContext`, plus the shared C# package's own suite | `dotnet test CoveExtensions.slnx`    | repo root              |
| UI           | An extension's UI bundle, plus the shared UI package's own suite                                                            | `npm run test`                       | the extension's UI dir |
| E2E harness  | The harness's own code, without Docker                                                                                      | `npm run test:unit`                  | `tests/e2e`            |
| End-to-end   | The assembled package installed into a released Cove container, driven over HTTP and a browser                              | `npm test -- --project=<e2eProject>` | `tests/e2e`            |

They are not interchangeable. An extension's C# suite needs a Cove source checkout and refuses to
build without one, which [Run the C# suite](#run-the-c-suite) covers.

## Choose what to test

Use the smallest test tier that can detect the relevant failure. Test domain rules with inputs and
outputs, components through rendered behavior and user actions, and host integration through the
assembled extension. Add coverage for meaningful regressions and failure modes; a new helper does
not automatically need its own test file, and no helper is extracted so that a test can reach it -
that moves the seam instead of testing the behavior. A regression test is written so you can watch
it fail against the unfixed code and pass after the fix.

For example, click a row's action and assert the callback receives that row's identifier. An
assertion that the source contains the call cannot establish that the rendered action works. Likewise, test the toolbar itself instead of rebuilding its output in a
test-only function. Avoid tests for indentation, helper names, export counts, or guarantees already
enforced by types or lint.

Source inspection is a fallback for a contract that cannot reasonably be exercised. State why it
is needed and keep the assertion limited to that contract. Prefer comparing actual manifest and
bundle exports when testing component registration.

Write a component test with React Testing Library and `user-event`. `render` and every `user` action
run inside `act`, so a committed render needs no flush and no wait. Query by role and accessible
name, so a control whose name drifts from the heading above it fails the query instead of passing on
a stale `aria-label`. Advance fake timers explicitly when testing debounce or timeout behavior. Do
not use fixed sleeps to guess when React has committed. Production-only build defines belong outside
test configuration; production bundle behavior is verified at the integration tier.

Do not mount a root by hand, and do not write a wait helper. Every component suite here goes through
the library.

Run checks appropriate to the changed behavior and required repository gates. Broaden the run when
shared code changes or failures reveal wider impact. Report skipped checks and environmental limits;
a successful build is not evidence that tests ran.

## Run the repo tooling tests

From the repo root:

```sh
npm test
```

That runs Node's own test runner over every `scripts/*.test.mjs` and `eslint.config.test.mjs`. The
subjects are the ESLint class rules and the scripts CI calls: the catalog validator, the catalog queries
the workflow runs (`ci-catalog.mjs`), the package assembler, the wire-type generator, the Cove version
resolver, the two host-import checks, and the shared file readers in `repo-files.mjs`. They are
fixture-driven, so this tier needs nothing but Node and a root install.

CI globs `scripts/*.test.mjs` rather than naming files, so a new test file there is covered as soon as
it exists. Its job installs no packages, so a test there can import only Node's own modules and the
repo's scripts. `eslint.config.test.mjs` needs ESLint, so the lint job runs it.

## Run the C# suite

From the repo root, run every test project the solution declares:

```sh
dotnet test CoveExtensions.slnx
```

Or one extension's project alone:

```sh
dotnet test --project extensions/Renamer/src/Renamer.Tests/Renamer.Tests.csproj
```

Or the shared C# package's suite alone:

```sh
dotnet test --project shared/Cove.Extensions.Shared.Tests/Cove.Extensions.Shared.Tests.csproj
```

**An extension's suite needs a Cove source checkout.** The tests stand up a real `CoveContext`, which lives in
`Cove.Data`, and `Cove.Data` is on no package feed. Without a checkout the build stops before any test
runs, with one error naming the project and how to point it at one. It does not fall back to a smaller
run. The extension itself builds and publishes with no checkout, which is what the release path does,
but its tests do not. [Configuration reference](./configuration#cove-source-selection) has the
precedence that decides where Cove is found.

The runner is xUnit on the Microsoft Testing Platform. `global.json` selects the platform and pins
the SDK, so read both values there rather than anywhere else.

Three things about this tier are worth knowing before you read its result:

- Only a project with its own runner is a test project. `shared/Cove.Extensions.Shared.Testing`
  holds test code shared across extensions, including the base class that emits an extension's wire
  document, but it carries no runner and runs nothing of its own. Its tests execute inside each
  extension's test project, through a derived class there.
- `shared/Cove.Extensions.Shared.Tests` is the shared package's own suite. It tests the package's
  behavior against a small model of its own, so a rule every extension relies on, such as how the
  options store answers a stored `null`, is tested once rather than in each extension. It needs no
  Cove checkout: the package reaches Cove only through `Cove.Plugins`, so it builds against the
  published packages too.
- The wire-document drift check lives in this tier. It emits the committed OpenAPI document from the
  extension's own endpoint registrations and fails when the two differ. [Development](./development#regenerate-the-wire-types-after-a-handler-change) has the
  rewrite-and-regenerate loop for an intended change. The same base class checks the spelling of every
  name and enum value in the document. A second test in each extension sends real HTTP requests and
  fails when an answer is not declared in the document.

`extensions/Renamer/src/Renamer.Tests/README.md` describes that project: its folder conventions and
the platform gates some of its tests carry.

## Run an extension's UI tests

From the extension's UI directory, for example `extensions/Renamer/src/Renamer.Ui/`:

```sh
npm run test
```

That generates the wire types first, then does one Vitest run. It is also one of the checks inside
`npm run verify`, which is what the pull-request build runs for a UI bundle.

`shared/ui-shared/` has its own suite, with the same commands. After a change there, run its suite and
the suite of each UI.

Every suite runs on the `node` environment, so a test that renders a component opens with
`// @vitest-environment jsdom`. None declares Vitest globals, so React Testing Library's automatic
cleanup never registers. An extension's UI cleans up after each test in `src/testSetupFile.ts`. A suite
in `shared/ui-shared/` calls `afterEach(cleanup)` itself.

An extension's UI tests send their requests through the real generated client to a scripted Cove, made
in `src/common/lib/testHost.ts`. Give each route the test needs an answer with `onRoute`. The type of
the answer comes from the wire document, and a request to any other route fails.

## Measure coverage

The Sonar workflow collects coverage this way, and either command works on its own.

From the extension's UI directory, or from `shared/ui-shared/`:

```sh
npm run test:coverage
```

That writes `coverage/lcov.info`. The records name each file relative to the repository root.

For the C# suite, from the repo root:

```sh
dotnet test --project extensions/Renamer/src/Renamer.Tests/Renamer.Tests.csproj -c Release \
  -- --coverage --coverage-output-format xml --coverage-output coverage.xml
```

That writes `TestResults/coverage.xml` in the Visual Studio coverage format. Sonar's C# analyzer
reads that format and does not read Cobertura.

Neither number gates anything locally. `coverage/` and `.sonarqube/` are build output and are
gitignored.

## Run the end-to-end suite

This tier needs Docker running. From `tests/e2e`:

```sh
npm test -- --project=<e2eProject>
```

`<e2eProject>` is the `tagPrefix` of the extension's `extensions/catalog.json` entry without the slash.
For Renamer that is `--project=renamer`. Omit `--project` to run every registered
suite.

Install the browser once first, with the command under
[Prerequisites and failure symptoms](#prerequisites-and-failure-symptoms).

Each Playwright worker brings up its own released Cove container and Postgres, installs the exact
file set the catalog entry's `artifacts` array declares, and drives the result over both the REST API
and a real browser. So this is the only tier that sees whether the host will load what a release
ships. It starts from an empty Cove each time and does not touch the Cove on your machine.

Go through `npm test` rather than calling Playwright directly. A `pretest` hook publishes every
extension that declares a suite, and that hook is what produces the output the harness installs; a
direct `npx playwright test` skips it and stages whatever happens to be on disk already. Staging
refuses an assembly or a UI bundle older than the sources it is built from and names the publish command
in the failure, so a stale build stops the run rather than being installed. The first run is slow, because
the hook also builds each UI bundle.

To write a suite, see [Add an end-to-end suite](./authoring-e2e). To change the harness, read
`tests/e2e/README.md`.

## Run one test or one subset

**C#.** Filter by class or by method, against the solution or against one project:

```sh
dotnet test CoveExtensions.slnx --filter-class "*DestinationResolverTests"
dotnet test CoveExtensions.slnx --filter-method "*DirectStudio_OutranksAncestorStudio"
```

Filter on the class name. Each C# test file holds one test class named after the file, so a pattern
built from a filename matches that class. When a filter matches nothing the summary still reads
`failed: 0`, which looks green; the run reports `Zero tests ran` and exits non-zero. Read the
`total` line, never the `failed` line.

**UI.** Pass a path. This example runs from Renamer's UI directory:

```sh
npm run test -- src/settings/options.test.ts
```

**Repo tooling.** Name the one file:

```sh
node --test scripts/generate-wire-types.test.mjs
```

**End-to-end.** Add a spec path or a tag selection to the project selection. From `tests/e2e`:

```sh
npm test -- --project=<e2eProject> --grep @smoke
```

Playwright exits non-zero when a `--grep` matches no test, so a selection that has gone stale fails
by name instead of passing over an empty set.

## What CI runs

Two CI legs run each extension's C# suite, and they differ by environment rather than by which tests
they hold. A third runs the shared package's suite.

- The **`test-cove-present` job** runs each extension's whole suite against Cove's source. A pull
  request and a push to `main` use the `minCoveVersion` that the extension declares. The daily run and a
  release tag add the newest Cove releases.
- The **`windows-build-test` job** does the same on Windows, at the highest floor the
  extensions declare. It is the only leg that executes the Windows-gated cases.
- The **`test-shared` job** runs the shared package's suite once, with `-p:CoveSourceMode=none`,
  against the published Cove packages an extension ships the package with.

Two more legs bear on the C# tier without running its tests.

- The **`build` job** builds and publishes with `-p:CoveSourceMode=none` and runs no tests. What it
  proves is narrower and worth having: the shipped assembly compiles against the published Cove
  packages alone, which is the boundary Cove documents for an extension.
- The **`csharp-format` job** checks Cove out at the declared floor and checks the format of the whole
  solution, test projects included. The analyzers run in the test jobs, whose builds cover every project
  with warnings as errors.

The **`js-lint` job** runs the tests of the end-to-end harness's own code, beside the lint checks.

The **`e2e` job** installs the build job's package into a running released Cove container. It is the only
leg that would notice a package the host refuses to load, and it is the safety gate.

- A pull request and a push to `main` run the whole suite against the `minCoveVersion` that the
  extension declares.
- The daily run and a release tag also test newer Cove releases, if there are any. On the newest stable
  release they run only the tests tagged `@smoke`. On the newest pre-release they run the whole suite,
  and a failure there does not block.
- A test that passes only on a retry still fails the run.

The end-to-end tier cannot run on GitHub's Windows runners: they fix Docker to Windows containers and
Cove ships no Windows image.

A catalog entry can declare `e2eShards` to split its suite over that many jobs. Each job runs one
Playwright shard and shows its number in the job name, such as `2/5`. An entry without the field gets
one job, and so does the `@smoke` leg. To run the tests of one failed shard, pass the same number from
`tests/e2e`:

```sh
npm test -- --project=<e2eProject> --shard=2/5
```

`ci.yml` aggregates every job into one `required-checks` job that asserts each result, and that
aggregate is what branch protection is meant to require. The catalog validator refuses an extension
without an `e2e/` folder, so a green aggregate means that every extension's suite ran.

Which status checks branch protection actually requires is a repository setting, not a file. Read it on
the settings for `main` rather than inferring it from this page.

## Prerequisites and failure symptoms

Each entry leads with the symptom, because that is what you arrive with.

- **A C# build stops with one sentence saying a Cove source checkout is required.** No checkout was
  available. The suite needs a real `CoveContext`, so it has no smaller set to fall back to.
  [Configuration reference](./configuration#cove-source-selection) has the knobs that point the build
  at one.
- **A C# run reports `Zero tests ran` and exits non-zero, with `failed: 0` in the summary.** Your
  filter matched nothing. Check the class name against the file's actual declarations rather than
  against its filename.
- **A cross-volume C# test skips with a reason naming a second filesystem.** Those tests need a real
  second mount. A `subst` drive supplies it on Windows and `/dev/shm` on Linux, so the skip means
  neither applied and you need to name a directory on another filesystem yourself. The variable is in
  [Configuration reference](./configuration#environment-variables); it refuses a directory that turns
  out to be on the same volume, rather than running the tests against the wrong code path.
- **A UI test run fails on a missing module under `wire/`.** The generated wire types are absent. The
  `test` script generates them first, so this only happens when you call Vitest directly. Generate
  them, or use `npm run test`.
- **`@cove-extensions/e2e` does not resolve.** The end-to-end packages are npm workspaces, and a root
  install is what symlinks the harness under that name. Run `npm ci` at the repo root, with
  workspaces, rather than installing inside `tests/e2e`.
- **Playwright reports a missing browser executable.** The browser download is a separate one-time
  step. From the repo root:

  ```sh
  npm run install:browsers --workspace @cove-extensions/e2e
  ```

- **An end-to-end run fails at container startup, before any assertion.** Docker is not running or
  its daemon is not reachable from your shell. Docker is needed for this tier only; nothing else on
  this page uses it.
- **An end-to-end run fails at install, naming a publish directory that does not exist.** The publish
  step did not run, which is what happens when Playwright is invoked directly instead of through
  `npm test`. This tier needs the .NET SDK for that reason, even though the suite itself is
  JavaScript.
- **An end-to-end test failed.** Playwright keeps a trace and a screenshot of each failed attempt in
  `tests/e2e/test-results/`. Open the trace with `npx playwright show-trace <path>`. The report can also
  have two notes:
  - `[browser]` has the page's uncaught errors, console errors and failed requests. A blank page without
    this note had not drawn yet.
  - `[infrastructure]` means that Cove did not answer `/health`, so the container failed and not the page.
- **An end-to-end test fails with "the page raised an uncaught error or an extension crashed".** The
  assertions can all have passed. The message holds the browser's own text.
- **An end-to-end page stays blank with `net::ERR_NETWORK_CHANGED`.** The host's network changed while the
  page loaded. `tests/e2e/README.md` has the cause and the fix.
- **Containers are still running after an interrupted end-to-end run.** Cleanup can be missed when a
  run dies mid-startup. `tests/e2e/README.md` has the commands.
