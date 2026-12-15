/**
 * A sentence drawn outside the settings page, with the settings path it names drawn as a link to
 * that page. A sentence that names no path is drawn as it is.
 *
 * The sentence stays one string because the same string is also a control's hover title and its
 * off-screen reason, where a link cannot go.
 */
import { navigateToUrl } from "@cove/runtime/components";

import { SETTINGS_PATH } from "./copy";

// Cove serves an extension's settings tab at `/settings/` plus the tab key the manifest declares.
const SETTINGS_ROUTE = "/settings/whisparr-sync";

export function SettingsPathSentence({
  sentence,
  onFollow,
}: Readonly<{
  sentence: string;
  /** Called once the page changes, for an overlay the host does not unmount with the page. */
  onFollow?: () => void;
}>) {
  const at = sentence.indexOf(SETTINGS_PATH);
  if (at === -1) {
    return <>{sentence}</>;
  }

  return (
    <>
      {sentence.slice(0, at)}
      <a
        href={SETTINGS_ROUTE}
        className="text-accent hover:underline"
        onClick={(event) => {
          // A modified press keeps the browser's own handling, such as opening a new tab.
          if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) {
            return;
          }
          event.preventDefault();
          // False means a page with unsaved changes kept the reader where they are.
          if (navigateToUrl(SETTINGS_ROUTE)) {
            onFollow?.();
          }
        }}
      >
        {SETTINGS_PATH}
      </a>
      {sentence.slice(at + SETTINGS_PATH.length)}
    </>
  );
}
