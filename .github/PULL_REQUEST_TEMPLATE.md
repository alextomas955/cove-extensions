## What changed

A short description of the change and why it's needed.

## How it was verified

- [ ] `dotnet build CoveExtensions.slnx` succeeds
- [ ] The C# tests of each changed extension pass:
      `dotnet test --project extensions/<Name>/src/<Name>.Tests/<Name>.Tests.csproj`
- [ ] `npm run verify` passes in each changed UI
- [ ] Checked in a running Cove, if the change affects what the extension does or shows
- [ ] Docs updated, or none needed

The build, the C# tests and `verify` need a Cove checkout at `../cove`.

Describe what you actually ran and observed.

## Safety check

- [ ] A change that moves, renames or deletes files keeps disk and database together and never
      overwrites a file

## Notes for reviewers

Anything reviewers should pay special attention to, or follow-up work left out of scope.
