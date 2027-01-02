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

/**
 * Every list of tokens shows this order. `$title` is first, because a new per-token replacement
 * starts with the first token.
 */
export const TOKENS: readonly TokenEntry[] = [
  { token: "$title", label: "Title", kind: "core", insert: "$title" },
  { token: "$date", label: "Date", kind: "optional", insert: "{ - $date}" },
  { token: "$studio", label: "Studio", kind: "optional", insert: "{ - $studio}" },
  { token: "$performers", label: "Performers", kind: "optional", insert: "{ - $performers}" },
  {
    token: "$resolution",
    label: "Resolution (e.g. 1080p)",
    kind: "optional",
    insert: "{ [$resolution]}",
  },
  { token: "$year", label: "Year", kind: "optional", insert: "{ [$year]}" },
  { token: "$tags", label: "Tags", kind: "optional", insert: "{ - $tags}" },
  { token: "$studioCode", label: "Studio code", kind: "optional", insert: "{ - $studioCode}" },
  {
    token: "$parentStudio",
    label: "Parent studio",
    kind: "optional",
    insert: "{ - $parentStudio}",
  },
  { token: "$director", label: "Director", kind: "optional", insert: "{ - $director}" },
  { token: "$duration", label: "Duration", kind: "optional", insert: "{ [$duration]}" },
  { token: "$videoCodec", label: "Video codec", kind: "optional", insert: "{ [$videoCodec]}" },
  { token: "$audioCodec", label: "Audio codec", kind: "optional", insert: "{ [$audioCodec]}" },
  { token: "$frameRate", label: "Frame rate", kind: "optional", insert: "{ [$frameRate]}" },
  { token: "$bitrate", label: "Bitrate", kind: "optional", insert: "{ [$bitrate]}" },
  { token: "$height", label: "Height", kind: "optional", insert: "{ [$height]}" },
  { token: "$width", label: "Width", kind: "optional", insert: "{ [$width]}" },
  { token: "$ext", label: "Extension", kind: "core", insert: "$ext" },
];
