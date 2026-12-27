/**
 * `token` must be a name of the `Tokens` class in `src/Renamer/Engine/TemplateEngine.cs`. `insert`
 * is the text that a chip inserts: an optional token comes in a `{}` group with its separator,
 * which disappears when the token is empty.
 */
export interface TokenEntry {
  token: string;
  label: string;
  kind: "core" | "optional";
  insert: string;
}

export const TOKENS: readonly TokenEntry[] = [
  { token: "$title", label: "Title", kind: "core", insert: "$title" },
  { token: "$studio", label: "Studio", kind: "optional", insert: "{ - $studio}" },
  {
    token: "$parentStudio",
    label: "Parent studio",
    kind: "optional",
    insert: "{ - $parentStudio}",
  },
  { token: "$studioCode", label: "Studio code", kind: "optional", insert: "{ - $studioCode}" },
  { token: "$director", label: "Director", kind: "optional", insert: "{ - $director}" },
  { token: "$bitrate", label: "Bitrate", kind: "optional", insert: "{ [$bitrate]}" },
  { token: "$date", label: "Date", kind: "optional", insert: "{ - $date}" },
  { token: "$year", label: "Year", kind: "optional", insert: "{ [$year]}" },
  { token: "$height", label: "Height", kind: "optional", insert: "{ [$height]}" },
  { token: "$width", label: "Width", kind: "optional", insert: "{ [$width]}" },
  {
    token: "$resolution",
    label: "Resolution (e.g. 1080p)",
    kind: "optional",
    insert: "{ [$resolution]}",
  },
  { token: "$videoCodec", label: "Video codec", kind: "optional", insert: "{ [$videoCodec]}" },
  { token: "$audioCodec", label: "Audio codec", kind: "optional", insert: "{ [$audioCodec]}" },
  { token: "$frameRate", label: "Frame rate", kind: "optional", insert: "{ [$frameRate]}" },
  { token: "$duration", label: "Duration", kind: "optional", insert: "{ [$duration]}" },
  { token: "$performers", label: "Performers", kind: "optional", insert: "{ - $performers}" },
  { token: "$tags", label: "Tags", kind: "optional", insert: "{ - $tags}" },
  { token: "$ext", label: "Extension", kind: "core", insert: "$ext" },
];
