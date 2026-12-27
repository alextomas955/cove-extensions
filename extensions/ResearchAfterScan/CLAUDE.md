# Research After Scan

Cove extension `com.alextomas955.researchafterscan`. When a Cove scan ends, it starts Cove's own Research
for the videos without a match. It has no page, no settings, no routes and no stored data.

The repo-root `CLAUDE.md` rules apply here. This file adds only what the code does not show.

- `ResearchRun` sets only the Research choices it needs. Every other one stays unset, so the Research
  Defaults that a person sets in Cove apply. Do not add a setting that Cove already has.
- `VideoMatchResult` is Cove's table and is not promised to extensions. Check the query in
  `UnmatchedVideos.cs` against each new Cove version.
- `IIdentifyService` and `IGenerateService` check no permission, and both take an empty id list as the
  whole library.
- There is no UI bundle, so `extension.json` declares no `jsBundle`.
