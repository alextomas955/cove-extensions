---
sidebar_position: 4
---

# Extension authoring patterns

How an extension in this repo is laid out, how its backend and UI share types, and the rules every
extension follows.

## Check the host first

Look in Cove before you write a job runner, a poller, a dialog, a request helper, a cache or an
authorization check. Rebuilding one of these is the most common way an extension gets code it does not
need.

- **C#:** `FullExtensionBase` and the services Cove registers give you jobs with progress and
  cancellation, migrations, event handlers, the extension store, the `DbContext`, repositories and
  authorization.
- **UI components:** `@cove/runtime/components` has the confirm and edit dialogs, form fields, list
  pages, pagers, filter dialogs, entity grids and selectors.
- **UI requests:** `extensionFetch` in `@cove/runtime/api` is the only fetch that carries the signed-in
  user's credentials.
- **Libraries:** `HOST_MODULES` in `shared/ui-shared/vite/createExtensionViteConfig.ts` lists the
  libraries that Cove serves to a UI bundle. Use `@tanstack/react-query` from that list for loading,
  errors and polling. A library that is not on the list ships inside your bundle, so it needs a clear
  benefit.

If a host feature exists and does not fit, say why in a comment where you replace it.

## Keep code simple

- Extract a module when it holds real domain logic, an external dependency, shared state, or behavior
  with several callers. A small feature can stay in a few files.
- A change that adds an abstraction says why it exists, what host, library or shared code was
  considered, and what code it replaces. If it replaces nothing, leave it out.
- Do not write a one-line wrapper, a service that only forwards, an interface with one implementation
  and no boundary behind it, or a helper that exists only for a test.
- Validate input at the boundary. Inside trusted code, do not hide a programming error behind a default
  value.
- Find the cause of a problem before you work around it. If a workaround stays, write down when to
  remove it.
- Keep unrelated cleanup out of a feature change.

## Place a module

| Kind               | What it is                                                        |
| ------------------ | ----------------------------------------------------------------- |
| **Feature**        | One capability, from request to result.                           |
| **Domain**         | Pure rules with no I/O. Testable without mocks.                   |
| **Model**          | A data or wire shape.                                             |
| **Infrastructure** | The only code that does I/O: HTTP, database, disk, store, timers. |
| **UI primitive**   | Presentation that knows nothing about the extension.              |
| **Tooling**        | Runs at commit, build or CI time, never in the extension.         |

- **UI:** a feature folder imports `common/`, `wire/` and `shared/`, never another feature. ESLint
  enforces this in every bundle the catalog lists.
- **C#:** a capability may call another capability. The client for another service never imports a
  capability.

### Folders

- **C#:** put a folder per capability at the project root, such as `Monitoring/` and `Import/` in
  Whisparr Sync. An extension with one large capability uses layers instead, such as Renamer's
  `Engine/`, `Planner/` and `Execution/`.
- **UI:** put a folder per feature directly under `src/`, next to `index.ts`, `wire/` and `common/`. Do
  not add a `features/` folder. A feature that only one other feature opens goes inside it, such as
  `settings/dry-run/`.
- Name a folder for the capability or the screen it serves, such as `Scene/` for the scene tab. Do not
  make a folder that collects everything touching one entity.
- When a capability has a C# part and a UI part, give both folders the same name.

### File names

A suffix says what kind of module a file is.

| Suffix                       | Kind                                                                                                        |
| ---------------------------- | ----------------------------------------------------------------------------------------------------------- |
| `*Store.ts`                  | Infrastructure: browser state that several mounted surfaces share                                           |
| `*Copy.ts`                   | Sentences the user reads                                                                                    |
| `use*.ts`                    | Hook: data access, or a browser effect that a view should not hold                                          |
| `*.tsx`                      | View                                                                                                        |
| `*Guard.cs`, `*Projector.cs` | Domain                                                                                                      |
| `*Port.cs`                   | Infrastructure: the class that does the database, disk or host I/O. An interface for it has the `I` prefix. |
| `*Reader.cs`                 | A read that a capability offers                                                                             |
| `*Endpoints.cs`              | Route classes                                                                                               |
| `*Job.cs`                    | A queued job                                                                                                |
| `*Contracts.cs`              | Wire shapes                                                                                                 |

Name any other file after what it holds, such as `tokens.ts`. Keep code without React out of the
component file when it has its own tests or more than one user.

Do not add `ui/`, `lib/` or `model/` folders inside a feature, and do not create a file only because a
suffix exists.

## Shared code

Put a module in `shared/` when it has one responsibility and a second extension can use it unchanged,
now or in planned work. Code for several features of one extension goes in its `common/ui/` or
`common/lib/`. Code for one feature stays in that feature.

Build a form from the fields in `shared/ui-shared`, and a dialog from the host's components. The host's
fields look the same but do less: `Field` does not connect its label to the control and has no helper
text, `SelectInput` always adds an empty option, and `NumberInput` does not clamp to `min` and `max`.

Use `FieldGroup`, not a `<label>`, above a row of chips. A label passes a click to the first control
inside it, so a click on the heading would delete a chip.

## The wire contract

- Every response is camelCase, both property names and enum values. It is a projection type in a
  `Contracts/` unit, never an EF entity.
- Requests bind without regard to case, so a request with the wrong casing still works.
- An extension's settings are stored under the PascalCase names of the C# record. Only code that reads
  the extension store directly, such as an e2e helper, sees them.
- Set an enum's wire spelling with
  `[JsonConverter(typeof(CamelCaseStringEnumConverter))]` on the enum type. A converter in the
  serializer options overrides the attribute with no warning.
- Never write a TypeScript wire type by hand. A wrong one compiles, and its fields are `undefined` at
  runtime.
- If a value cannot be generated, test it against text you copied from the server. An expected value
  computed from the module under test always agrees with it.

`npm run generate:wire` writes `src/wire/` from the committed `wire/openapi.json`: the types, one
function per route, and the TanStack Query helpers. A hook calls
`useQuery(renamerGetOptionsOptions())` and writes no path, method or query key. Import the types with
`import type`.

The generated client sends every request through `extensionFetch`. Its settings are in
`shared/ui-shared/src/extensionRequest.ts`. Each UI has a `src/common/lib/wireErrors.ts`, which
registers `hostErrorInterceptor` on that client. The interceptor turns a refused request into an
`ApiError` with its status. Copy that file, `src/common/lib/testHost.ts` and `src/testSetupFile.ts`
from an existing UI into a new one.

Give every route a `.WithName()`, and start the name with the extension's name: `RenamerGetOptions`,
not `GetOptions`. Endpoint names must be unique across everything loaded in Cove. The name also becomes
the generated function's name, so a rename breaks its callers.

The document also lists the refusals that Cove and ASP.NET Core send before a handler runs: 400, 401,
403 and 415. The test base adds them from the route's metadata.

## Frontend rules

- Use named exports, and no barrel files. The one default export is the bundle entry in `index.ts`.
- Put data access in a `use*` hook, not in a view. Keep state that lives and dies with one component in
  that component. Do not create a `hooks/` folder.
- State from the server lives in the TanStack Query cache, also when several components share it or it
  outlives one. Write a `*Store.ts` only for browser state that several mounted surfaces share, such as
  a toggle, or where the cache cannot do the job. Say why at the top of the file.
- For a confirmation or a short edit form, use the host's `ConfirmDialog` or `EditModal`. For a menu, or
  a modal with its own layout, use `useOverlayKeys` from `shared/ui-shared`. Add no overlay library, and
  do not use the native `<dialog>` element. It makes the rest of the page inert and covers Cove's
  toasts.
- Style only with the Tailwind token classes that Cove emits. Any other class has no effect, and
  `npm run check:host-classes` reports it.
- Do not put an accent class and a neutral class on one property. In Cove's stylesheet `border-border`,
  `bg-card` and `text-secondary` win over `border-accent`, `bg-accent` and `text-accent`, in any order in
  `className`. For a selected state, replace the neutral classes. An accent class with `hover:` or `focus:`
  does work beside a neutral class.
- Use `text-muted` only for a label, or for text that repeats a fact. Its contrast is too low for the only
  place of a fact. Use `text-secondary` there.
- Make each view work at 320 px. See [Phone layouts](#phone-layouts).
- Never use `dangerouslySetInnerHTML`.
- Handle an optional wire field where you read it. Do not silence it with `as` or `!`.
- Show a failed request. A `catch` that returns an empty list makes a broken route look like an empty
  library.
- When a name must match something in Cove or in C#, such as a component key, say so in a short
  comment.

## Phone layouts

These rules keep the extensions alike on a phone. Write the phone layout in plain classes, and the layout for
640 px and up with `sm:`. Most phones on their side are wider than that, so they get the `sm:` layout. Nothing may need
a sideways scroll or a tooltip to be read on a touch screen. Where classes cannot do that, as in the dry run of
Renamer, choose the layout with `matchMedia`: below 640 px, or too low, or with no hover.

| Part                         | Below 640 px                                                                                                              |
| ---------------------------- | ------------------------------------------------------------------------------------------------------------------------- |
| Table or list with columns   | Each row stacks its cells: the name that tells the row apart first, then one line for each other column, then the badges. |
| Settings row                 | The label stands on the first line and its control below it, as wide as the row. A switch stays beside its label.         |
| Rule with a key and fields   | The key and the remove button share the first line. The fields stand below it, one on each line.                          |
| Text with buttons beside it  | The text takes the whole width. The buttons stand below it and share the width.                                           |
| Dialog with a list or a form | It fills the screen. The title and the buttons stay in view, and only the part between them scrolls.                      |
| Short question               | Cove's `ConfirmDialog`, which stays a card.                                                                               |
| Filter chips                 | Two columns, or more lines. Never one line that scrolls sideways.                                                         |
| Grid of fields or cards      | One column.                                                                                                               |

- A control is at least 44 px high. An icon alone is 44 by 44 px. `Button`, `TextInput`, `Select` and
  `Toggle` in `shared/ui-shared` do this already. For your own markup, use `min-h-11 sm:min-h-0`.
  A link in a line of text uses `reach` in Whisparr Sync, which does not move the lines apart.
- A file name, a path and a title wrap with `break-words`, in a box with `min-w-0`. Use `truncate` only where
  the whole text is also on the same screen.
- A control that stands in one of Cove's own bars is as high as the controls beside it.
- What only hover reveals also needs `[@media(hover:none)]:opacity-100`.
- In a flex row that has to become two lines, give the first part `min-w-full sm:min-w-0`.

To check a view, open it at 390 and at 320 px, and at 780 by 390 px for a phone on its side.

## Rules that must not regress

- Run a background database read as System, through `RunAsSystem` in
  `shared/Cove.Extensions.Shared`. With too few permissions, Cove returns zero rows and no error.
- A job that serves a user's request still runs as System, and checks each entity against that user.
- A caught failure ends in one place: a typed answer the caller reports, or exactly one log line. An
  expected cancellation writes no error.
- Work stopped by a shutdown is `Cancelled`, never `Failed`.
- If a backend cannot do something, it does not implement that role interface. Add no `Supports*`
  check, and do not throw for a version mismatch.
- Never store, build in memory or return a list that grows with the library. Store totals and page the
  rows.
- Keep a journal as rows in the extension's own table, with a retention window. Do not keep it as
  one value in the extension store. A large value there breaks the extension's whole settings page and
  survives a reinstall.

## Tests

- An extension has one backend test project. It needs Cove's source and does not build without it.
- Mirror the source folders. You do not need one test file per source file.
- Create the database with `CoveContextFactory`, and take it as `DbContext`. It builds Cove's real
  `CoveContext`, so the test gets Cove's unique indexes and its `SaveChangesAsync`. Shipped code cannot
  name `CoveContext`, because `Cove.Data` is not published.

[Testing](./testing#choose-what-to-test) says what to test. The `e2e` job is the safety gate.
Dead-export, version-drift and import-direction checks run in `ci.yml`'s `js-lint` job. See
[What blocks a merge](./development#what-blocks-a-merge).
