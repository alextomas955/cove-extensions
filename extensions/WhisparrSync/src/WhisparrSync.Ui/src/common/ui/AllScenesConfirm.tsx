/**
 * The question before "Monitor all scenes". It opens at once and can be answered at once, while Cove
 * still counts the scenes.
 */
import { presentOverlay } from "@cove-extensions/ui-shared";

import { useSceneCount, type SceneCount } from "../lib/useSceneCount";
import type { MetadataSource, WhisparrEntityKind } from "../../wire";
import {
  ALL_SCENES_CONFIRMATION,
  COUNTING_FAILED,
  countingScenes,
  SCENES_WAIT_FOR_A_RESUME,
  SCOPE_ALL_SCENES,
  scenesListed,
} from "./copy";
import { PortaledConfirm } from "./PortaledConfirm";

interface AllScenesQuestion {
  /** Left out where the page shows the one entity the question is about. */
  readonly title?: string;
  readonly kind: WhisparrEntityKind;
  readonly entityIds: readonly number[];
  /** The one Whisparr uses. Null where it was not read. */
  readonly source: MetadataSource | null;
  readonly downloadsPaused: boolean;
}

function countSentence(count: SceneCount, { kind, entityIds, source }: AllScenesQuestion): string {
  switch (count.kind) {
    case "counting":
      return countingScenes(source);
    case "notCounted":
      return COUNTING_FAILED;
    case "counted":
      return scenesListed({ ...count, asked: entityIds.length, kind });
  }
}

export function AllScenesConfirm({
  title,
  onConfirm,
  onCancel,
  ...about
}: Readonly<AllScenesQuestion & { onConfirm: () => void; onCancel: () => void }>) {
  const count = useSceneCount(about.kind, about.entityIds);
  const waits = about.downloadsPaused ? `\n\n${SCENES_WAIT_FOR_A_RESUME}` : "";
  const message = `${countSentence(count, about)} ${ALL_SCENES_CONFIRMATION}${waits}`;

  return (
    <PortaledConfirm
      label={SCOPE_ALL_SCENES}
      title={title}
      message={message}
      destructive={false}
      onConfirm={onConfirm}
      onCancel={onCancel}
    />
  );
}

/** For a selection handler, which has no React tree to draw the question in. */
export async function askAllScenes(question: AllScenesQuestion): Promise<boolean> {
  const answer = await presentOverlay<true>((finish) => (
    <AllScenesConfirm {...question} onConfirm={() => finish(true)} onCancel={() => finish(null)} />
  ));
  return answer === true;
}
