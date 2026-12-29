---
paths:
  - "**/*.cs"
---

# C#

Read `website/docs/contributing/authoring-patterns.md` before you add or move a file, a route or a
wire type. It has the folders, the file-name suffixes and the wire contract. This file has the rules
that apply to every C# change.

## Host contract

- Implement `IExtension` from `Cove.Plugins`, normally by subclassing `FullExtensionBase`.
- `extension.json` is the only source of identity, and its `entryDll` must equal the built assembly
  name. Do not override the base class's identity properties. An override replaces the manifest
  value with no warning.
- A job receives an `IJobProgress` that already carries the sub-task and unit counts Cove's job view
  shows. Write no progress model.
- A service that takes a scope factory by constructor injection takes `IExtensionServiceScopeFactory`,
  never `IServiceScopeFactory`. Cove does not track a scope of the second one, and can dispose the
  container while the work still runs.

## Endpoints

- Declare a permission gate on every route. Cove lets any signed-in account call a route that declares
  none, whatever its permissions.
- Cove enforces the declaration before the handler runs, so a handler does not repeat it. With
  authentication off, Cove gives every caller every permission.
- A handler checks what a route cannot declare: one entity, a permission that depends on the request,
  and what a job may touch.
- An in-process test host does not run Cove's check. A test there compares what each route declares,
  and an end-to-end test on a Cove with authentication on proves the refusal.

## Structure

- The entry class holds only what Cove calls: service registration, route mapping, the manifest,
  events and migrations. Handlers, jobs and queries are classes of their own in the folder of their
  capability.
- Use a partial class for source-generated members, or to group the host overrides of the entry
  class. If a partial file would work as a class with its own constructor, make it one.
- A job body lives with the work it runs, not with the endpoint that enqueues it.
- Delete a member that no production code calls.

## Failures

- A caught failure ends in one place: a typed answer the caller reports, or exactly one
  `[LoggerMessage]` line.
- Work stopped by a shutdown is `Cancelled`, never `Failed`.

## Simplifying must not drop a guarantee

Before you call a simplification equivalent, check the diff for each of these: the System principal,
the check of each entity against the caller, the two rules under "Failures", the bounded table behind
a journal, and the order of file operations and undo steps.
