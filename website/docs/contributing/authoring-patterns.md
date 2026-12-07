---
sidebar_position: 4
---

# Extension authoring patterns

This page explains how an extension in this repo is _shaped_ - the folder conventions, the wire
contract, and the correctness rules every extension shares. It is the reasoning behind the terse rules
in the repo-root `CLAUDE.md`; when you add an extension or reshape one, follow those rules and read here
for the why.

## Check the host before writing infrastructure

Cove hands an extension most of the machinery an extension would otherwise build. On the backend
that is `FullExtensionBase` and the services reached through DI: job definitions that arrive with an
`IJobProgress` and a cancellation token, migrations, event handlers, the extension store, the
host-provided `DbContext`, and the repositories and authorization helpers in Cove's own interfaces.
On the frontend it is `@cove/runtime/components`, the host's component barrel - confirm and edit
dialogs, form fields, list pages, pagers, filter and bulk-edit dialogs, entity grids, multi-select,
list URL state - and `@cove/runtime/api`, whose `extensionFetch` is the only fetch that carries the
signed-in user's credential.

The host also serves a small set of libraries through its import map, listed in
`shared/ui-shared/vite/host-externals.json`. `@tanstack/react-query` is one of them, so a query
library costs an extension bundle nothing and the host already mounts its provider above the tree an
extension renders in. Prefer it to a hand-written loading-and-error state machine or poll loop. A
dependency the import map does not serve is bundled, so it needs a benefit worth the bytes.

Reimplementing any of this is the most common way an extension grows code it does not need. Where a
host capability exists and genuinely does not fit, name it and say why where the replacement lives:
Renamer polls its own `job-status` route because the host's job route requires unrestricted read,
which a scoped account does not have.

## Keep related code together

Extract a module when it isolates substantial domain logic, an external dependency, shared state,
or behavior with multiple callers. A small feature can remain in a few files. Naming conventions
do not require a separate layer, interface, or helper for every operation. Keep trivial expressions
with their caller, and test them through the behavior they affect.

Use the simplest implementation for current supported cases. Add configuration and extension points
for demonstrated requirements. Naming conventions guide placement; they do not justify renaming or
splitting working code on their own. Existing code may predate this guidance, so preserve its behavior
without copying unnecessary structure or comment density.

Investigate configuration and dependency problems before adding compensating code. Record the removal
condition for a necessary workaround. Validate external inputs at boundaries; within trusted code,
rely on established invariants and avoid default values that conceal programming errors.

A new abstraction answers three questions in the change that introduces it: why it exists, what host,
library or shared code was considered instead, and what code it replaces. No answer to the third
means it is speculative. A one-line wrapper, a service that forwards to another, an interface a
single class implements with no inversion behind it, and a helper extracted only so a test can reach
it all fail that test. Keep an unrelated cleanup out of a feature change; report the defect and fix
it on its own.

Use these responsibilities to place modules that need to exist:

| Kind               | What it is                                                          |
| ------------------ | ------------------------------------------------------------------- |
| **Feature**        | a capability slice that coordinates one use case end-to-end         |
| **Domain**         | pure, deterministic rules - no I/O, unit-testable with zero mocks   |
| **Model**          | a data or wire shape                                                |
| **Infrastructure** | the only code that touches I/O - HTTP, DB, disk, host store, timers |
| **UI primitive**   | business-agnostic presentation                                      |
| **Tooling**        | runs at commit/CI/build time, never at extension runtime            |

Classify a file by what it _is_, then place it by its tier's convention. Modules depend downward
(toward models) and sideways onto shared code - never upward, and never across sibling features.

On the frontend, lint enforces the last part rather than leaving it to review: importing a sibling
feature slice is an error, and the route between two features is `common/` or the extension entry.
Nothing needs configuring per extension - the rule finds each UI bundle through `catalog.json`.

## Structure each tier to its own idiom

The backend and the frontend are separate build artifacts that talk over an HTTP wire. Their honest
seam is the wire contract, not a shared folder layout - so do not force the two to mirror each other.

- **The C# backend** is sliced by capability at the project root, alongside foundation folders. An
  extension that is one rich capability layers it by domain instead, which is what Renamer does today:
  `Engine/`, `Planner/`, `Execution/` beside `Api/`, `Contracts/`, `Options/`. An extension
  covering several capabilities would carry a folder per capability there instead, each named for what
  it does.
- **The UI** is sliced by feature directly under `src/`, next to `index.ts`, `wire/`, and `common/`.
  Renamer's are `settings/` and `rename-action/`.

Where a capability spans both tiers, give both halves the same name, differing only in each tier's
casing. That is intended alignment - you find both halves instantly - not duplication to collapse.

### No `features/` wrapper

Slices live at the tier root, not under a `features/` directory. That wrapper is a large-app pattern;
in a plugin that is almost entirely slices it adds a level that separates nothing. A sub-concern
reachable from only one slice nests under it - Renamer's dry-run modal is `settings/dry-run/` because
you open it only from the settings panel.

### Name by capability, not by entity

Slice the backend by what the code _does_, never by the entity it touches. A folder named for an
entity becomes a home for everything that entity touches, which is how a slice stops having a
boundary. So monitoring two kinds of entity is one monitoring folder, not one folder per kind; and a
folder that projects an entity's status is named for the projection, never given the entity's bare
name, which would masquerade as an entity home. Renamer's `Planner/` and `Execution/` are the shape to
copy: both are named for the work, and neither names a media kind.

### Let the filename suffix carry the kind

Inside a slice, the suffix tells you the kind - `*Logic.ts` is domain, `*Store.ts` is infrastructure,
`use*.ts` is a data hook, `*.tsx` is a view, `wire/` is the generated wire model; in C#, a
`*Guard` or `*Projector` is domain, a `*Port` is infrastructure, and a `*Contracts` unit holds wire
shapes. Read the suffixes actually in use off the tier before adding a new one, and add one only when
it names a kind the existing set cannot. Don't add `ui/`, `lib/`, or `model/` sub-folders that only restate the suffix. Give a
section its own folder only when it holds more than one file.

## Two levels of shared code

"Shared" is reserved for **repo-level, cross-extension** code - the frontend package
`shared/ui-shared` and the backend package `shared/Cove.Extensions.Shared`. A module earns a
place there when multiple extensions use it unchanged. Keep code local until there are concrete
callers that benefit from sharing it.

Before adding to one of them, check whether the host already provides it. Cove exposes shared runtime
modules and a component library to extensions, and reimplementing those is the most common way this
rule gets violated.

Reach is necessary but not sufficient. A module earns a place in a repo-level package when it has one
named responsibility and a second extension that can use it unchanged - one that exists, or one in
work already planned. Written for a single caller against a use case nobody has, it is a framework
with no users, and it will be shaped wrong when the second caller arrives.

The shared form primitives are the case where the check lands the other way, and they are worth
knowing before you reach for the host versions. The host's `Field`, `TextInput`, `TextArea`,
`NumberInput`, `SelectInput` and `SaveButton` do render standalone and themed, outside `EditModal`
and without a provider. They are also a smaller set: the host `Field` nests its control instead of
pairing it with `htmlFor` and has no helper text, `SelectInput` always prepends an empty option and
is not generic over the value type, and `NumberInput` does not clamp to `min` and `max`. The shared
set adds `FieldGroup` as well, which exists because a `<label>` forwards a click to its first
labelable descendant - a label wrapped over a chip row turns a click on the heading into a deleted
chip. So build a form from the shared primitives and the dialog shell from the host's components,
and do not collapse the first into the second.

The frontend package's `src/` is **flat**: `index.ts` sits beside the component and logic modules with
no subdirectory between them. That is the suffix-as-kind rule applied, not an omission - at this size a
`ui/` and `lib/` split would only restate what the filenames already say.

Code shared by several features of a _single_ extension is not "shared" - it lives in that extension's
own `common/` folder, which _is_ split into `common/ui/` and `common/lib/`. A component carrying one
extension's branding is local, so it belongs in that extension's `common/ui/`, not in the repo-level UI
package.

**The deciding test is reach, not a directory name.** Ask whether every extension could use the module
unchanged: if yes it is repo-level, if only one extension can it belongs in that extension's `common/`,
and if only one feature can it stays inside that feature's slice. Business-agnosticism is what the test
measures - never whether the code happens to be presentational.

## The wire contract

A response an extension writes is camelCase, property names and enum values alike, because that is the
convention on the external boundary (the Cove host). Every response the UI reads is a projection type,
never a live domain object, so the backend can evolve without breaking the wire.

**A request is not automatically the same.** The host serializer binds incoming properties
case-insensitively, so a request body is free to carry another spelling, and one here does: an
extension that persists a settings blob sends that blob back in the spelling it stores. Read the casing
off the server for each direction rather than assuming one convention covers both, and expect a request
body an extension parses itself to answer to whatever options that parse names.

**Derive the contract; do not restate it.** A hand-written TypeScript wire type is checked by the
compiler against itself and never against the server, so a wrong one still type-checks and every field
then reads `undefined` at runtime with nothing failing anywhere. That has shipped here. Where you
cannot derive a type, pin the wire values in a test whose expectation you transcribe by hand from the
server's own spelling - an expectation computed from the module it checks agrees with itself forever
and reports nothing.

The C# handler signatures are the source of truth, and each tier has one home:

- **C#** - a `Contracts/` unit in the assembly. Define an enum once, beside the behavior that owns
  it, and give it a neutral home only when a second slice needs it - a vocabulary file that exists
  before a second reader does is a layer with one member. Declare an enum's wire spelling on the enum
  TYPE, never on a serializer options
  object: an options-level converter outranks a type attribute rather than agreeing with it, so a
  second declaration can drift and win silently.
- **TypeScript** - `src/wire/`, generated by `npm run generate:wire` and gitignored. Import the
  types with `import type` so they erase at runtime and a consuming `*Logic.ts` module stays
  offline-gate clean. Do not hand-write a parallel `contracts.ts`; that is the restatement this rule
  removes.

Between the two sits `wire/openapi.json`, committed. A test emits it from the shipped endpoint
registrations and fails when the committed copy no longer matches, so the document cannot go stale
without a red build, and the TypeScript is a pure function of it.

A handler's return type cannot describe what answers in front of it, so the emitter adds those
responses itself: Cove's authorization middleware refuses a caller with `401` or `403` as plain JSON,
and ASP.NET Core refuses a wrong content type with `415` and an unbindable body with `400`, both with
no body. They are derived from the route's own metadata, so a new route carries them without saying
anything. A second test drives every mounted route over HTTP and fails when the server answers a
status or a media type the committed document does not declare.

The same run writes the whole of `src/wire/`: the types, a function per operation, and the TanStack
Query helpers over them. A hook calls `useQuery(renamerGetOptionsOptions())` or
`useMutation(renamerSaveOptionsMutation())` and writes no path, method, query key or response type
of its own - all six come from the document.

The generated client takes its fetch from `src/common/lib/wireClient.ts`, which is hand-written and
lays `HOST_CLIENT_CONFIG` from `@cove-extensions/ui-shared/extensionRequest` over the generated
defaults. That is where the host's authenticated `extensionFetch` is bound in. The generator refuses
an extension that has no such module, because a client left on the global `fetch` carries no
credential and every request answers 401. `src/common/lib/wireErrors.ts` registers the shared
`hostErrorInterceptor`. It turns a refused request into an `ApiError` carrying its status, which is
what an error branch reads.

Every route carries a `.WithName()`, which is both its ASP.NET endpoint name and its `operationId`
in that document. Endpoint names must be unique across the host process, which every installed
extension shares, so prefix each with the extension's own name: `RenamerGetOptions`, not
`GetOptions`. A generator names its output from the `operationId`, falling back to the method and
path when there is none, so a route without a name produces a symbol that moves whenever the route
does. Treat a rename as a breaking change to the generated client.

## Frontend conventions

Use named exports (the one default export is the bundle entry object in `index.ts`) and avoid
barrel files.

Data access belongs in a named `use*` hook rather than inline in a view, and hooks are not collected
into a `hooks/` folder. The hook is where the request, subscription or poll lives; it does not oblige
a `*Store.ts` beside it. A store is for a request lifecycle or state that outlives one component or
is shared by several, and a hook that reads one route has neither. The suffixes name kinds of module
so you can tell them apart - they do not require that every kind be present.

A confirmation, or an edit form over a few fields, uses the host's `ConfirmDialog` or `EditModal`.
What is left is the overlay the host has no component for: a menu, or a modal with a body of its own.
Those rest on one small hand-rolled foundation, a focus, keyboard and outside-click hook offering two
navigation modes, menu and dialog. It is deliberately neither a component library nor the native
`<dialog>` element - the two modes keep Escape and focus semantics that differ on purpose, and either
alternative would flatten that difference or add a second focus manager.

Use only the host's Tailwind token classes and never `dangerouslySetInnerHTML`. Keep the generated
wire types honest: a field the server may omit stays optional and is handled where it is read, rather
than widened, asserted away with `as`, or silenced with a non-null `!` to make the build pass. A
failed request surfaces as something the reader can act on; a `catch` that returns an empty list
makes a broken route look like an empty library. Where the host contract can't be read from the
code - slot props arriving at the top level, a component key that must match a C# literal
byte-for-byte - leave a short comment.

## Correctness rules that must not regress

- Background database reads run as the System principal through one shared seam - under an anonymous
  principal Cove's authorization filters return zero rows with no error.
- Unexpected suppressed failures retain useful structured diagnostics. Avoid duplicate logs across
  layers; expected cancellation needs no error log.
- On shutdown, work classifies as cancelled, never as failed.
- When a backend can't honor a role or a version, it simply doesn't implement that role interface -
  there is no capability probe and no version-mismatch throw to trip over.
- A journal that must persist lives as rows in a table the extension owns, bounded by a retention
  window, never as one growing value under a host store key: a value under one key puts every writer
  into a read-modify-write race, and one such value has already grown large enough to fail an
  extension's whole settings page.

## Testing and tooling

Mirror the source folders so a test is easy to find from its subject. An extension has one backend
test project, and it references Cove's own source unconditionally, so every test in it compiles and
runs together. There is no mode that silently drops a test from the set.

The folder convention does not require one test file per source file. Group tests around observable
behavior and meaningful failure modes. [Testing](./testing#choose-what-to-test) describes test
selection and synchronization.

What the tests need from Cove is the configured context, not the type. `CoveContextFactory`
constructs a real `CoveContext` and hands it back as `DbContext`, which is the type the host supplies
at runtime and the only one the extension's own code names. Two things a hand-rolled context over
`Cove.Core` entities would not carry are what these tests are for: Cove's EF model, including the
`(ParentFolderId, Basename)` unique index, and Cove's `SaveChangesAsync` overrides, which derive every
touched file's `Path`. Take the context as `DbContext` in a new test, and name `CoveContext` only
where you construct one.

The containerized end-to-end job is the real safety gate. Copy-paste, dead-export, dependency-drift, and import-direction checks run as
merge gates in the lint workflow. Only a check a CI workflow runs is a gate - an entry in the local
hook runner is advice a contributor can skip, so wire a check you need enforced into a workflow.
