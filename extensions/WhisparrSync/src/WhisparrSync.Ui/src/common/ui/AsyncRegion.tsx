import type { ReactNode } from "react";
import { Spinner } from "@cove-extensions/ui-shared";

import type { AsyncRegionState } from "./asyncRegionLogic";
import { LOADING } from "./copy";

// The spinner is hidden from a screen reader.
const READING = (
  <div role="status" aria-live="polite" className="mt-8 flex justify-center">
    <Spinner />
    <span className="sr-only">{LOADING}</span>
  </div>
);

export function AsyncRegion({
  state,
  outageNotice,
  // Defaulted here, so an omitted slot takes the spinner and an explicit null renders nothing.
  reading = READING,
  content,
  failed,
}: Readonly<{
  state: AsyncRegionState;
  /** Drawn above kept content when a later read failed. */
  outageNotice?: ReactNode;
  /** Pass `null` for a surface that must draw nothing while it reads. */
  reading?: ReactNode;
  content: ReactNode;
  failed: ReactNode;
}>) {
  switch (state.status) {
    case "reading":
      return <>{reading}</>;
    case "content":
      return (
        <>
          {state.outage ? outageNotice : null}
          {content}
        </>
      );
    case "empty":
      return null;
    case "failed":
      return <>{failed}</>;
  }
}
