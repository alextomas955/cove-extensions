# Whisparr Sync

Cove extension `com.alextomas955.whisparrsync`. It synchronizes Cove with the user's Whisparr
instance. Cove holds the Whisparr API key server-side and calls outward. Whisparr downloads on its
own machine, and nothing downloads that the user did not ask for.

The repo-root `CLAUDE.md` rules apply here. This file adds only what is specific to Whisparr Sync.

## Target

The extension targets Whisparr v5 only, through `/api/v5`. Whisparr v5 keeps scenes as movies, and
a delivery names its file under `movieFile`. The extension handles scene items only. It ignores v5
feature movies and JAV items.

## Metadata source

A v5 instance uses exactly one scene metadata source: StashDB (the default) or ThePornDB. The
person chooses it in Whisparr, and Whisparr locks it after the first add. The extension reads the
source from the instance and follows it for identity, import matching and the Missing tab. It never
chooses a source itself. An id from the other source matches nothing on that instance.

## Identity and routing

- `extension.json` is the only source of identity (id, name, version, description, host floor,
  file names). The base class's identity properties are virtual, and a C# override replaces the
  manifest value with no warning. Override none of them.
- The API route prefix is `/api/extensions/` plus `Id`, computed on instance members at runtime,
  never a literal.
- Every endpoint declares its permission gate on the route, and its handler checks the principal
  again. Both read one shared array.
- The host's middleware enforces the route declaration before the handler runs. The test host does
  not run that middleware, so a route test reaches only the handler's check.

## C# structure

- The entry class holds only what Cove calls. Each folder registers its services in its own
  `*ServiceRegistration` and maps its routes in `*Endpoints` classes. `WhisparrSync.cs` and
  `WhisparrSync.Api.cs` call them.
- A service that opens a scope injects Cove's `IExtensionServiceScopeFactory`, never
  `IServiceScopeFactory`. Cove does not track a scope of the second one, and can dispose the container
  while a job still runs.
- `JobQueue` starts every job, in a tracked scope and as System. A job is a scoped class.
- A job that a person pressed and that the setup stops throws, so Cove shows it as failed. A job that
  nobody pressed waits for the setup and reports its linking as failed with `RunReport.ReportLinking`.
- A job acts on the Whisparr that is connected when it starts, not when it was pressed. A job that
  changes Whisparr reads the setup through `SetupRecheck`, then takes its client from
  `WhisparrTargets.ResolveForRunAsync` with the address that reading checked.
- JSON from Whisparr or a metadata source is read only in `Whisparr/`, `Providers/` and the webhook
  reader in `Import/`. Other folders get records and a `WhisparrAnswer<T>`.

## UI structure

- A hook returns a press as the `Press` union of `common/lib/pressLogic.ts`. A job's status becomes a
  `Run` in `common/lib/run.ts`. The setup is read through `useSetup`, and what the account may do
  through `useAccess`.
- A sentence lives in the `*Copy.ts` of the folder that shows it. `settings/settingsCopy.ts` holds
  what the settings page itself or several of its folders show. `common/ui/copy.ts` holds the
  sentences that several slices show and the parts they are made of.
- A runtime import between copy modules spells the `.ts` extension, because the e2e specs load them
  under Node.
- Copy says scene, never movie, series or episode, except where it quotes the name of a Whisparr
  setting. A sentence that depends on the connected metadata source takes the source's name as an
  argument.
- A failure message says what failed and what to do. It never says to change the version of Whisparr.

## The one anonymous route

- The inbound import callback is the only route that responds without a Cove permission. A test
  checks that count.
- It is declared with the SDK's anonymous convention.
- It is authenticated by a secret this extension generates and stores server-side. The secret is
  accepted in a header or in the address.
- A route that declares no gate is admitted anonymously, with only a host warning. Declare a gate on
  every other route.

## The library card surfaces

- The host mounts its card slot in the grid display mode only, and the toolbar slot in every mode. So
  a control that gates card badges can be pressed where no badge can mount, and the disclosure of
  that is on the control.

## Settings component name

The name the C# UI manifest advertises and the key in the `components` map of the bundle entry's
default export must match byte for byte. On a mismatch the host renders the tab and heading and an empty component,
with no error. Verify agreement between the actual manifest and bundle registrations. Follow the
root testing policy when choosing how to exercise that contract.

## Generated or hand-composed request to Whisparr

Use the generated client package `Whisparr5.Net`.

- A new request goes through the generated client. Add it hand-composed only when the generated
  model cannot express the body, and say which member it cannot express.
- Hand-composed requests go through `WhisparrTransport` so the same transport bounds apply.
- The notification create and update carry a body built from the schema the instance itself returned.
  Its flags differ per instance, so a fixed member set cannot express it.
- Send one write per studio change. Whisparr saves the studio a second time in the
  background from each write's copy, so the first of two writes in a row can undo the second.
- Stream the exclusions read because its row count grows with the library. Stream the studio and
  performer works reads because a large entity's answer passes the read bound the generated
  client buffers within. Keep per-operation memory bounded independently of library size.
- The package's own registration fixes the address and key, and both are settings a person edits. So
  `WhisparrTransport` makes the generated classes itself and sets address, key and time limit on each
  request.
- The generated client applies no response bound, no redirect cap and no timeout of its own. Both
  named clients of `WhisparrTransport` cap redirects. The bounded one also caps the response, and the
  reader of a streamed answer sets its own bound.
- The add resources declare one acquisition-suppressing flag each and they differ: studio and
  performer declare `searchOnAdd`, the scene resource declares `addOptions.searchForMovie`.

## Where an e2e spec lives

`e2e/tests/` holds one directory per capability, named the way the C# folders and the UI slices are:
`monitoring`, `missing`, `scene`, `library`, `syncing`, `linking`, `import`, `renaming`, `settings`.
`host` is the exception: it holds the specs about the host contract. Playwright collects the
directory recursively, so a new one needs no configuration.

`e2e/lib/` holds one file per subject, such as `page-steps.mjs`, `job-steps.mjs` and
`whisparr-instance.mjs`. A spec follows a job of this extension with `followJob`, which checks how the
job ended.

A `*.ui.spec.mjs` spec drives the browser against answers it supplies itself. It starts no
instance. It opens with `// @ts-check` and answers through `answerRoute`, so the UI's `typecheck`
refuses an answer the server cannot give.

A spec that connects an instance resolves `e2e/lib/connected-fixture.mjs`. It owns one Cove
installation per test, addresses it from both the browser and the API client, and starts the
Whisparr v5 instance.

## Secrets

The Whisparr API key and the callback secret live in tables this extension owns, never in the
extension store. Cove's bulk extension-data route returns every stored value whole. The performers
that were visible in Whisparr also have a table, one row each, because their number grows with the
library. Everything else stays in the one fixed-size options blob.

## Docs

Every user-facing document, including the manifest description, describes only what exists. A
capability described before it ships is a defect.
