# Changelog

User-facing changes, newest first.

## 0.1.0 - First release

**Research After Scan starts Cove's Research by itself each time a scan ends.** Research finds the title, date,
studio, performers and tags of a video on your metadata servers. Without this extension, you select the
videos and start it yourself. You need Cove 1.9.0 or later, and at least one metadata server in Cove.

**Make a backup before the first scan.** The first scan takes the videos in your library that have no match yet,
also your older ones. It leaves out videos that Research could not match before. Cove has no undo for Research.
On a large library, the job that starts after that scan, **Research unmatched videos**, can take days. If you use
Renamer with **Auto-rename on update**, Renamer can rename or move the files of the videos that get a match.

**Look at Research Defaults in Cove before that scan.** They say how sure Cove must be of a match, and whether it
may create new performers, studios and tags. To keep a video out, mark it **Organized**.

- **It does not replace what you filled in.** A title, date or studio that a video has stays. Performers, tags and
  links are added to the ones it has. A cover that you chose stays. A cover that Cove made by itself is replaced.
- **It makes missing fingerprints first**, so that Cove can recognize a video by its picture.
- **Each video gets one try.** When no server knows a video, or Cove is not sure enough, later scans do not
  take it again. When Cove is not sure enough, choose the scene yourself in Cove's **Tagger**. Videos for which
  Research failed are tried again.
- **Everyone who may scan can start it**, also without permission to run Research.
- **It sends what Research always sends** to your metadata servers: the fingerprints of each video and, when
  those find nothing, its title and file name.
