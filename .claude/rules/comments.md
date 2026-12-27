---
paths:
  - "**/*.{cs,ts,tsx,mjs,cjs}"
  - "**/*.{csproj,props,targets,yml,yaml,ps1,sh}"
  - "**/.editorconfig"
---

# Comments

Name a type and its members so that they need no comment. Write a comment only for a fact a reader
would get wrong without it:

- A domain rule the code does not show, such as a routing precedence order.
- An edge case that is not obvious, and why it is handled that way.
- An external limit: the Cove ABI, a host API limit, a wire casing, a platform path rule.
- A safety or security reason, such as resolving symlinks late to shrink a TOCTOU window.
- A concurrency, performance or consistency assumption, such as `CoveContext` not being thread-safe.
- A contract the signature cannot show: what null means, what throws, ordering, a unit.
- A temporary workaround, with the condition for removing it.

## Do not write

- A sentence that restates a name, or that would still be true above different code.
- A walkthrough of the code below it, or an explanation of the language or framework.
- A comment on every member of a group because one of them needed it.
- A sentence about a member that is absent, or about a design that was not chosen. That goes in the
  commit message. The exception is an alternative that looks safe and is not: "Compared over
  fixed-width digests, so the comparison time does not tell a caller how much of a guess was right"
  stops someone simplifying to `==`.
- A comparison of an enum member with its neighbors, unless its name misleads.
- The history of an edit, or a comparison with code that is no longer there.
- A line number, count, version, date, hash or timing. It goes stale with no signal. Name the thing
  instead ("the rollback catch", not "the catch at :153"). A limit the reader must know is an
  external fact, so keep it.
- Capitals for emphasis, or arrows.

## Length

One or two sentences. State each fact once, on the type or field that owns it.

A longer block is allowed in three places: the contract of a boundary interface, the meaning of each
setting in a settings record, and a safety invariant that protects a user's files. The same test
applies to every sentence there.

Bring a file to these rules when you change it. A comment-only cleanup is allowed as its own change.

## Describe what the code does

Check the code path before you describe behavior. "The retention window has to be measured from the
earliest batch" is a requirement. "Is measured from the earliest batch" is a claim, and it is false
if the purge reads each batch's own timestamp. If the code does not do what it should, describe what
it does, name the consequence, and report the defect.

## C# XML docs

- Write them on a boundary a caller must satisfy without reading the other side: the `IExtension`
  surface, the shared package, a port or role interface. A type with no such contract gets none.
- A wire type or enum member gets a comment only when its name does not say what it means or when
  the server sends it.
- Write a `<param>` only for a parameter whose null, unit or limit is not obvious.
- No docs on tests or generated code.
- `CS1591` and `CS1573` are off on purpose. Add no analyzer that requires docs.

```csharp
// Bad: restates the signature.
/// <summary>Gets the user by id.</summary>
User GetUserById(int id);

// Good: states the contract.
/// <summary>Resolves <paramref name="candidate"/> to its canonical on-disk path.</summary>
/// <remarks>Throws when the target escapes the allowed roots.</remarks>
string ResolveCanonicalPath(string candidate);
```

## JSDoc

- Write it where a caller must know something the signature does not show. Never on a test.
- Use prose with `@param` and `@returns`. XML tags render as literal text.
- Add no lint that requires docs.
