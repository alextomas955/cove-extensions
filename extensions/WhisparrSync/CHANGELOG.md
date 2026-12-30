# Changelog

User-facing changes, newest first.

## 0.1.0 - First release

**Whisparr Sync lets you use Whisparr from inside Cove.** Monitor studios, performers and scenes, find the
scenes you are missing, and get the downloads added to your library with their details.

**You need Cove 1.9.0 or later, and Whisparr v5.** Whisparr v5 has only develop builds. This version is tested
with build 5.0.0.511. In Cove, you also need the metadata server that your Whisparr uses, StashDB or ThePornDB.
Each root folder in Whisparr must be a Cove library path, or a folder inside one.

**Run the library sync before you monitor much.** It tells Whisparr which scenes you already have, so that
Whisparr does not download them again. It can take hours on a large library. Keep Cove running until it ends.

### What you can do

- **Monitor from Cove.** Monitor studios, performers and scenes, one or several at a time. Search for the
  monitored scenes, or exclude scenes. **Monitor all scenes** on a large studio can start very many downloads.
- **See what you are missing.** The **Missing** tab on a studio or performer page lists the scenes that
  Whisparr knows and you do not have. It warns you when you may already have a scene.
- **Get downloads in your library.** When Whisparr imports a file, Cove adds it with its title, cover, date,
  studio and performers. A video keeps the details it already has, but Cove can add performers and tags.
- **Delete in Cove.** When you delete a video and its file, Whisparr stops monitoring the scene. This works for
  files that Whisparr Sync linked or imported. You can choose to exclude the scene, or to leave it monitored.
- **See Whisparr's status** on cards, on a tab of each video and in a widget for the home page.
- **Use it with Renamer.** Renamer can name each download, and Whisparr still finds the file.

### What it changes outside Cove

- **A `.wsync` folder in each library path that Whisparr uses.** It has hard links to your files, which take
  no extra space. Your own files are not moved, copied or renamed. Do not delete this folder while you use
  Whisparr. A drive that cannot make hard links does not work.
- **The folder that Whisparr has for a scene.** When Whisparr already has a scene that you link, its folder
  there becomes one inside `.wsync`.
- **A connection in Whisparr**, named **Cove Whisparr Sync**. It tells Cove about each download.
- **Whisparr's Performers page.** It can show more performers, from the scenes you have. This monitors and
  downloads nothing. You can turn it off in the settings.
- **Whisparr's own renaming.** Whisparr Sync keeps it off while Renamer is on, so that only one renames files.
- **The tag name for older scenes.** **Monitor new releases** sets it to `start-date` in Whisparr if it is
  empty. Without a tag name, Whisparr excludes the older scenes.

These stay when you uninstall Whisparr Sync.

### Limits

- It works with scenes only, not with JAV or feature movies, and with one Whisparr.
- A video without an ID from the metadata server that Whisparr uses is skipped. It can show as missing, and
  Whisparr can download it again. Run Cove's **Research** on such videos first.
- When Whisparr replaces a file that Whisparr Sync linked, your old file stays and uses space. If Whisparr
  downloaded the old file itself and it was not linked, Whisparr deletes it or moves it to its recycling bin.
- Accounts other than the owner's need a role with permission to use Whisparr Sync. Restart Cove once after
  the installation to see that permission.
