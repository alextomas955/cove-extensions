# Whisparr Sync

Cove extension `com.alextomas955.whisparrsync`. It synchronizes Cove with the user's Whisparr
instance. Cove holds the Whisparr API key server-side and calls outward. Whisparr downloads on its
own machine, and nothing downloads that the user did not ask for.

The repo-root `CLAUDE.md` rules apply here. This file adds only what is specific to Whisparr Sync.

## Target

The extension targets Whisparr v5 only, through `/api/v5`. Whisparr v5 keeps scenes as movies, and
a delivery names its file under `movieFile`. The extension adds, monitors and links scene items only. It
ignores JAV items.

A feature movie that Whisparr downloaded is imported as one video. Its id is never a scene id. It travels
in a member of its own and never as `RemoteId`, and this extension's tables hold it under a `MovieKey`.
Cove's remote ids never get it. When Cove moves or renames its file, the extension has Whisparr use the
file there, and only in a folder with the name of the movie's folder in Whisparr. Whisparr takes every video in the
folder of a movie for that movie, and deletes the whole folder with it.

## Metadata source

A v5 instance uses exactly one scene metadata source: StashDB (the default) or ThePornDB. The
user chooses it in Whisparr, and Whisparr locks it after the first add. The extension reads the
source from the instance and follows it for identity, import matching and the Missing tab. It never
chooses a source itself. An id from the other source matches nothing on that instance.

## Routing

- The API route prefix is `/api/extensions/` plus `Id`, computed on instance members at runtime,
  never a literal.

## C# structure

- The entry class holds only what Cove calls. Services are registered in `WhisparrSync.Services.cs`,
  grouped by folder. Each folder maps its routes in `*Endpoints` classes.
- `JobQueue` starts every job, in a tracked scope and as System. A job is a scoped class.
- A job that the user pressed and that the setup stops throws, so Cove shows it as failed. A job that
  nobody pressed waits for the setup and reports its linking as failed with `RunReport.ReportLinking`.
- A job acts on the Whisparr that is connected when it starts, not when it was pressed. A job that
  changes Whisparr reads the setup through `SetupRecheck`, then takes its client from
  `WhisparrTargets.ResolveForRunAsync` with the address that reading checked.
- A class that reads the library takes the base `DbContext`. The extension compiles against Cove's entity
  assembly, not against the one that holds `CoveContext`, and Cove registers its context under the base
  type.
- JSON from Whisparr or a metadata source is read only in `Whisparr/`, `Providers/` and the webhook
  reader in `Import/`. Other folders get records and a `WhisparrAnswer<T>`.

## UI structure

- A hook returns a press as the `Press` union of `common/lib/press.ts`. A job's status becomes a
  `Run` in `common/lib/run.ts`. The setup is read through `useSetup`, and what the account may do
  through `useAccess`.
- A sentence lives in the `*Copy.ts` of the folder that shows it. `settings/settingsCopy.ts` holds
  what the settings page itself or several of its folders show. `common/ui/copy.ts` holds the
  sentences that several slices show and the parts they are made of.
- A runtime import between copy modules spells the `.ts` extension, because the e2e specs load them
  under Node.
- Copy says scene, never series or episode, except where it quotes the name of a Whisparr setting. It
  says movie only about a feature movie. A sentence that depends on the connected metadata source
  takes the source's name as an argument.
- A failure message says what failed and what to do. Only the message for a Whisparr that is too old says
  to change the version of Whisparr.
- Whisparr v5 has no release, so only its latest version is supported, with no fallback for an
  older one. `ConnectionFailureClassifier.OldestSupported` is the build that the referenced
  `Whisparr5.Net` is generated from, which its README names. Raise it with each update of the package.

## The one anonymous route

- The inbound import callback is the only route that responds without a Cove permission. A test
  checks that count.
- It is declared with the SDK's anonymous convention.
- It is authenticated by a secret this extension generates and stores server-side. The secret is
  accepted in a header or in the address.

## The library card surfaces

- The host mounts its card slot in the grid display mode only, and the toolbar slot in every mode. So
  a control that gates card badges can be pressed where no badge can mount, and the disclosure of
  that is on the control.

## Generated or hand-composed request to Whisparr

Use the generated client package `Whisparr5.Net`.

- A new request goes through the generated client. Add it hand-composed only when the generated
  model cannot express the body, and say which member it cannot express.
- Hand-composed requests go through `WhisparrTransport` so the same transport bounds apply.
- The notification create and update carry a body built from the schema the instance itself returned.
  Its flags differ per instance, so a fixed member set cannot express it.
- Send one write per studio change. Whisparr saves the studio a second time in the
  background from each write's copy, so the first of two writes in a row can undo the second. Make each
  change through `StudioChanges`, with the read that it needs inside.
- Stream the exclusions read because its row count grows with the library. Stream the studio and
  performer works reads because a large entity's answer passes the read bound the generated
  client buffers within. Keep per-operation memory bounded independently of library size.
- The package's own registration fixes the address and key, and both are settings the user edits. So
  `WhisparrTransport` makes the generated classes itself and sets address, key and time limit on each
  request.
- The generated client applies no response bound, no redirect cap and no timeout of its own. Both
  named clients of `WhisparrTransport` cap redirects. The bounded one also caps the response, and the
  reader of a streamed answer sets its own bound.
- The add resources declare one acquisition-suppressing flag each and they differ: studio and
  performer declare `searchOnAdd`, the scene resource declares `addOptions.searchForMovie`.

## Where an e2e spec lives

`e2e/tests/` holds one directory per capability, named the way the C# folders and the UI slices are.
`host` is the exception: it holds the specs about the host contract. Playwright collects the
directory recursively, so a new one needs no configuration.

A spec follows a job of this extension with `followJob`, which checks how the job ended.

A `*.ui.spec.mjs` spec drives the browser against answers it supplies itself. It starts no
instance. It opens with `// @ts-check` and answers through `answerRoute`, so the UI's `typecheck`
refuses an answer the server cannot give.

A spec that connects an instance resolves `e2e/lib/connected-fixture.mjs`. It owns one Cove
installation per test, addresses it from both the browser and the API client, and starts the
Whisparr v5 instance.

## Secrets

The Whisparr API key and the callback secret live in one table this extension owns, never in the
extension store. Cove's bulk extension-data route returns every stored value whole.

What grows with the library has a table of its own: the performers that were visible in Whisparr, the
downloaded files, the downloaded movies and the deleted scenes. The downloaded files also hold each file
that Whisparr was given, and say which scene a video had before its ID changed. The downloads that wait
for Cove's Research have one too, so that a restart does not lose them. `WhisparrSync.Data.cs` maps them.
The settings are the one fixed-size options blob.

## Docs

In comments and documents, the person who uses Cove is "the user" and this code is "this extension".

Every user-facing document, including the manifest description, describes only what exists. A
capability described before it ships is a defect.
