---
id: settings
title: Settings reference
sidebar_position: 7
---

Every Whisparr Sync setting, grouped by the section it appears in on the **Whisparr Sync** settings
tab (Settings → Extensions → Whisparr Sync), in the order the page shows them. Defaults are what a
fresh install uses.

## Where Whisparr holds your folders

This section appears only when there is a folder to list. Whisparr reaches your files at its own
paths, and the section lists each Cove library folder whose Whisparr path Cove could not work out,
plus each one you set yourself. Each row pairs the library folder with the path Whisparr reaches it
at, or _no path yet_.

Each row starts with one of three labels. **Settled** means the path works and there is nothing to
do. **Needs a path** means Cove could not work the path out and a path you type would settle it.
**Nothing to settle** means the folder holds no file Cove can check a path with, so no path would
change anything.

| Control            | What it does                                                                                                                                                  |
| ------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Path field         | The path your Whisparr reaches this library folder at. The empty field reads _Leave it blank to let Cove work the path out again._ Saving it blank does that. |
| Save               | Checks the path with Whisparr and stores it. It is stored at once, not by **Save changes**.                                                                   |
| Change             | Opens the path field on a row that is already settled.                                                                                                        |
| Withdraw this path | Removes the path in force, on a row where no new path can be typed.                                                                                           |

Until a folder has a path, adding a studio, performer or scene whose files are in it is refused
with _Cove doesn't know where Whisparr keeps this folder. Settle it on the settings page._ See
[Link the files you already own](./linking.md) for what Cove builds inside those folders.

## Connection

The Whisparr instance Cove keeps in step with. Whisparr Sync works with Whisparr v5 only. Whisparr
v5 has no release channel yet, so use a develop build.

### Fields

| Setting          | What it does                                                                                      | Default     | Valid values                                                                                                                                                                                            |
| ---------------- | ------------------------------------------------------------------------------------------------- | ----------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr address | The address Cove itself reaches Whisparr on.                                                      | Empty       | An absolute `http` or `https` URL, including the port, for example `http://whisparr:6969`. No scheme is added for you: an address without one counts as no address, and the page asks you to enter one. |
| API key          | The key Cove authenticates to that instance with. Read it from Whisparr's own Settings → General. | None stored | Whisparr's API key, as that instance shows it. Leave the field blank to keep the key already stored.                                                                                                    |

The address is the one **Cove** reaches Whisparr on, which is not always the one your browser uses.
If Cove runs in a container, that is usually the container name and port rather than `localhost`.

### What the section tells you

Two lines above the fields, which measure different things and are never merged:

- **Whisparr reported \<version\> · verified \<when\>** - the version string that instance sent, and
  when a test against the stored address last read it. It reads _Whisparr version not verified yet_
  until a test succeeds.
- **Whisparr last reachable \<when\>** - when the instance last answered a **Test connection** at
  the stored address, even an answer that turned the key down. It reads _Whisparr has not answered
  yet_ until one does.

Only **Test connection** moves either line. Monitoring, searching and every other request to
Whisparr leave them as they were, so an old time does not mean Whisparr stopped answering. A test
that reaches Whisparr and fails moves the reachable line and leaves the version line as it was.

Beside the API key, one of four states: _Key is set_, _Key not stored_, _New key will be saved_, or
_Key will be removed when you save_.

### Controls

| Control          | What it does                                                                                                                                                                                                                                                                                                                                                                                                                                      |
| ---------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Test connection  | Asks the instance who it is and reports the answer. When a key is already stored and you have changed nothing, it tests the **stored** connection, and that is the only test that updates the version line. When you have edited the address or typed a key, it tests that pair and records no version, because the instance it reaches may not be the stored one. Any test of the stored address that gets an answer updates the reachable line. |
| Save changes     | In the bar at the foot of the page, present only while something is unsaved. Stores the address, the key if you typed one or cleared it, and the replacement-file behaviour. **Discard** beside it returns every field to what is stored.                                                                                                                                                                                                         |
| Clear stored key | Marks the stored key for removal. It is removed when you save, not when you press this.                                                                                                                                                                                                                                                                                                                                                           |
| Keep stored key  | Undoes **Clear stored key** before you save.                                                                                                                                                                                                                                                                                                                                                                                                      |

Editing the address clears a test result, because the result described the address that was in the
field when it ran. Trailing slashes and letter case do not count as an edit. With the address edited
and the key field blank, **Test connection** is unavailable and says _Enter the Whisparr API key to
test this address._

### What a failed test says

Five answers, kept apart on purpose, because each sends you somewhere different:

| The page says                                                                                                                      | What it means                                                                                                            |
| ---------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------ |
| Enter the Whisparr address and API key above…                                                                                      | Nothing was entered, so nothing was tried.                                                                               |
| Nothing answered at \<address\>…                                                                                                   | The request left Cove and got no answer. Check the address, and that Cove can reach it.                                  |
| Whisparr turned that API key down…                                                                                                 | Something answered and refused the key. Check the key, not the address.                                                  |
| \<address\> answered, but not as a Whisparr API…                                                                                   | Something is at that address, but it is not Whisparr's API.                                                              |
| That instance is \<app\> \<version\>, not Whisparr… / That instance is Whisparr \<version\>, which this extension does not manage. | Whisparr's API answered on a version this extension does not manage, or another \*arr application answered in its place. |

## Import webhook

The address Whisparr calls when it finishes an import.

| Setting          | What it does                          | Default                                             | Valid values                                                                                                                                        |
| ---------------- | ------------------------------------- | --------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------- |
| Callback address | The address Whisparr is told to call. | Built from the address your browser reached Cove on | An absolute `http` or `https` URL. Only its scheme, host, port and path prefix are used; the route after that and the secret are always Cove's own. |

Correct the address when Whisparr reaches Cove somewhere other than you do - a different host name
inside a container network, or Cove behind a reverse proxy on a subpath. Your correction is stored
when you register, so it survives a page refresh.

The address shown carries the callback secret, because that is the form you would paste into Whisparr
by hand. The address **Register in Whisparr** writes carries no secret at all: the secret goes in a
request header.

### Controls

| Control              | What it does                                                                                                            |
| -------------------- | ----------------------------------------------------------------------------------------------------------------------- |
| Copy URL             | Copies the address as shown, secret included, for pasting into Whisparr yourself.                                       |
| Register in Whisparr | Writes the callback into the connected instance, then reads its notification list back and reports what it found there. |

Registering twice leaves one entry: the second registration moves the existing one rather than adding
a second.

### What the status line says

| The page says                                              | What it means                                                                                                 |
| ---------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------- |
| Cove has not checked this instance for its callback yet.   | Nothing has asked this instance. Not the same as absent.                                                      |
| Cove's callback is not registered at this address.         | Cove looked, and Whisparr holds no callback at the address shown.                                             |
| Registered, but no import has reached Cove through it yet. | The registration is there. Nothing has arrived through it, which is what a wrong callback address looks like. |
| Registered, and imports are reaching Cove through it.      | Deliveries are arriving.                                                                                      |

When Whisparr refuses a registration, the status line adds what Whisparr answered, such as
_Connection refused (localhost:5073)_, and names the address an earlier registration still points
at. Whisparr tests the address before it saves it, so it refuses
an address it cannot reach itself. A Whisparr that runs in Docker reaches Cove at
`host.docker.internal`, not at `localhost`.

A delivery that lands in one of the folders Cove keeps for Whisparr is given a place in your own
library first, and it is that place Cove records. Where Cove can find no place for it, the delivery
is refused and the page says _Cove could not give this downloaded file a place in your library, so
it was left where Whisparr put it._ The file itself is left untouched where Whisparr put it. See
[Link the files you already own](./linking.md) for what those folders are.

A standing note appears while deliveries carry the secret in the address, where proxies and load
balancers record it. Registering again from the page moves it out of the address, and the note clears
itself once a delivery arrives that way. There is no dismiss control: it goes when the fact goes.

## When Whisparr replaces a file

What happens to the scene Cove already holds when Whisparr delivers a better file for it.

| Setting           | What it does                                                     | Default         | Valid values                                    |
| ----------------- | ---------------------------------------------------------------- | --------------- | ----------------------------------------------- |
| Replacement files | Decides whether the scene keeps its old file beside the new one. | Keep both files | **Keep both files**, **Keep only the new file** |

- **Keep both files**: both files stay, until Cove's next scan notices the old one is gone. Nothing
  is removed from disk.
- **Keep only the new file**: the new file replaces the old one in the scene. The old file stays on
  disk for Whisparr to remove.

**Save changes** stores the choice.

## Sync your library to Whisparr

Tells Whisparr about the scenes you already own, and links your files to what it holds. Nothing here
is stored as a setting.

| Control                    | What it does                                                                                                                                                                                           |
| -------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Count what would sync      | Counts your scenes as **Not yet in Whisparr**, **Already in Whisparr**, **Of those, with no file recorded** and **Skipped, no StashDB link** (or ThePornDB). Once a count exists it reads **Refresh**. |
| Also monitor what it syncs | Off each time the page loads. When on, the run also monitors each scene it registers. Monitoring a scene downloads nothing by itself.                                                                  |
| Sync library to Whisparr   | Unavailable until a count exists. Asks you to confirm, then runs in the background. Its progress appears in Cove's job list. Nothing is downloaded.                                                    |

[Link the files you already own](./linking.md#starting-the-run-that-finishes-the-job) says when to
run it again.

## Options with no control in the page

Three options exist in Whisparr Sync's stored settings and have **no control on the settings tab**.
They are listed here because they are part of what the extension stores, not because you can set them
from the page.

| Option                      | What it is for                                                                     | Default                                  | Read today                  |
| --------------------------- | ---------------------------------------------------------------------------------- | ---------------------------------------- | --------------------------- |
| Callback host               | The host the callback address is built on before a registration exists.            | Blank - derived from the request host    | Yes                         |
| Metadata provider endpoints | The address of StashDB and of ThePornDB in Cove, where it is not the standard one. | Blank - each provider's standard address | Yes, by the import path     |
| Default monitor scope       | The scope used when a caller does not ask for one. Both scopes are non-grabbing.   | Future Scenes                            | Yes, by both monitor routes |

**Callback host** you never type directly: it is written for you from the callback address you edit,
which is what makes that edit survive a refresh.

**Metadata provider endpoints** tells Cove where to find the metadata source your Whisparr uses.
Leave it blank unless Cove reaches that source at a non-standard address.

**Default monitor scope** is the scope a monitor request is carried out at when it names none. Both
the single-entity route and the bulk one read this same stored value, so a selection cannot behave
differently from a click. The entity menu and the selection bar both name a scope for a studio, so
in the shipped interface this decides a studio's scope only for a request that came from somewhere
else.

Saving the settings tab never touches any of the three: the page submits no value for them, and a
save leaves whatever is stored exactly as it was.
