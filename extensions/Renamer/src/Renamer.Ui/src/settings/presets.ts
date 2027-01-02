/**
 * A preset never sets the folder, so moving files stays the user's choice. Each optional token sits
 * in a `{}` group with its separator, and an empty token takes the separator with it.
 */
interface Preset {
  label: string;
  filenameTemplate: string;
}

export const PRESETS: readonly Preset[] = [
  // The default template, so that the user can go back to it.
  { label: "Date - Title [Resolution]", filenameTemplate: "{$date - }$title{ [$resolution]}" },
  { label: "Title [Resolution]", filenameTemplate: "$title{ [$resolution]}" },
  { label: "Studio - Title [Resolution]", filenameTemplate: "{$studio - }$title{ [$resolution]}" },
  { label: "Date - Title", filenameTemplate: "{$date - }$title" },
  { label: "Performers - Title", filenameTemplate: "{$performers - }$title" },
];
