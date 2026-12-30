import type { SceneDetailView } from "../wire";
import { SceneFooter } from "./ReadScene";
import { SceneFacts } from "./SceneDetails";
import { MOVIE_NO_LONGER_IN_WHISPARR, MOVIES_ARE_MANAGED_IN_WHISPARR } from "./sceneCopy";

/** Without an action, because the server refuses every one on a movie. */
export function ReadMovie({ view }: Readonly<{ view: SceneDetailView }>) {
  return (
    <>
      <SceneFacts view={view} profileChange={null} />
      {view.refusal === "none" && (
        <p className="text-sm text-secondary">
          {view.state === "notAdded" ? MOVIE_NO_LONGER_IN_WHISPARR : MOVIES_ARE_MANAGED_IN_WHISPARR}
        </p>
      )}
      <SceneFooter whisparrUrl={view.whisparrUrl} exclude={null} />
    </>
  );
}
