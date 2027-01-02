# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

People who run their own Cove, the self-hosted media library, and set up its extensions themselves.
They are comfortable with server addresses, ports and API keys, and many run Whisparr beside Cove.
They are not developers. They open an extension's page to get one thing done, such as connecting a
service, fixing a failed check or renaming a batch of files, and then leave.

## Product Purpose

Community extensions that add capabilities to Cove. They are personal and unofficial, and not
affiliated with the Cove project.

- Renamer renames files to a pattern built from the metadata Cove holds and files them into
  folders. A dry run lists every change first. **Rename all files** asks only for a confirmation, and
  auto-rename, which the user turns on, has no preview. A rename can be undone for 7 days.
- Whisparr Sync connects Cove to a Whisparr v5 instance. It reports what the instance holds,
  monitors studios, performers and scenes, lists missing scenes, and links imported files into the
  Cove library. Whisparr downloads only what the person monitored or searched for. A monitored item can
  download later by itself.
- Research After Scan starts Cove's own Research when a scan ends, for the videos without a match. It
  fills empty fields, adds performers, tags and URLs, and can replace a cover that Cove made from the
  video itself. It has no page and no settings: its job in Cove's job list is all it shows.

Success means a person completes the task on the first attempt, understands what each action will
change before they start it, and can tell what went wrong and how to fix it when something fails.

## Operating Context

- Every surface renders inside Cove's own pages: a settings tab, a tab on a scene, studio or
  performer page, a card badge, a toolbar button, a selection-bar action or a dashboard widget.
- Cove supplies the theme at runtime. Extensions ship no CSS of their own and use only Cove's
  Tailwind token classes and Cove's runtime components.
- Libraries reach millions of files. Long operations run as background jobs that report counts.
- Users often reach these pages while setting up a second service in another browser tab, so
  directions name the exact place in Cove or Whisparr where a setting lives.

## Capabilities and Constraints

- An extension looks and behaves like a native part of Cove. It uses Cove's settings primitives,
  label style, type scale and colors, never a visual identity of its own.
- Cove's design guidelines for extension UI apply: clear entry points, a loading, empty and error
  state for every view, and no silent broadening of what a query or action covers.
- A control that cannot act yet stays visible and says why it is unavailable.
- Anything that changes files on disk or makes Whisparr download is a separately named action,
  confirmed before it runs when it covers many items.
- Terminology follows the services: Cove's words for library objects (video, studio, performer,
  library path) and Whisparr's words for its own (monitored, exclusion list, root folder, quality
  profile).

## Brand Commitments

- Voice: plain, natural English, as Cove, Sonarr and Plex write it. Short active sentences, one word per
  meaning, and the literal phrase over a metaphor. A cause and its effect stay in one sentence. A row of
  very short sentences reads like a machine wrote it.
- The name of a scene, video, studio or performer stands apart from the words around it: on its own line or
  in medium weight, without quotation marks, and as a link where it can be opened.
- Lists, menus and cards start with what people need most. What stops, excludes or deletes comes last.
- No em dashes. No filler, no restated headings, no text that repeats what a control or its result
  already says.
- Signal lightly that the extensions are unofficial. Never copy Cove's branding.

## Evidence on Hand

- User docs and screenshots: `extensions/Renamer/docs/`, `extensions/WhisparrSync/docs/`
  and `extensions/ResearchAfterScan/docs/`, published at alextomas955.github.io/cove-extensions.
- Screenshots come only from a disposable Cove with invented data, never from a real library.

## Product Principles

1. Native first: if Cove has a component or a style for it, use that.
2. Say what will change before it changes, and what changed after.
3. Every failure names its cause and the one step that fixes it.
4. One way to say one thing: the same kind of direction, status or refusal reads the same in every
   view.
5. Show only what the person can act on now; detail goes behind a disclosure or into the docs.

## Accessibility & Inclusion

Every control is reachable by keyboard and named for screen readers. A disabled control must carry its
reason in its accessible name, so the reason is announced once.
