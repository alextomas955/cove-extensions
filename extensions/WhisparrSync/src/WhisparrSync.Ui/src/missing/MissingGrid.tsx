/** The cards of one page. */
import { EntityCardGrid } from "@cove/runtime/components";

import type { MissingCard as MissingCardView } from "../wire";
import { MissingCard } from "./MissingCard";
import type { CardPress } from "./missingCardLogic";
import { runCovers, type MissingRun, type RunNarrowing } from "./missingRunLogic";
import type { PressCard } from "./useCardPresses";
import type { Ticks } from "./useTicks";

export function MissingGrid({
  cards,
  provider,
  ticks,
  presses,
  running,
  narrowing,
  onPress,
  setupReason,
  coveLinks,
}: Readonly<{
  cards: readonly MissingCardView[];
  provider: string;
  ticks: Ticks;
  /** The last press on each card, by the scene's identifier at the provider. */
  presses: ReadonlyMap<string, CardPress>;
  /** The run this browser started and is still waiting on, or null where none is. */
  running: MissingRun | null;
  /** The search and the filters in force. */
  narrowing: RunNarrowing;
  onPress: PressCard;
  /** Why no card verb can be sent while a setup check fails, or null once every check passed. */
  setupReason: string | null;
  /** False for an account Cove shows no settings page to. */
  coveLinks: boolean;
}>) {
  return (
    // The narrowest a card is drawn is the card size of Cove's list page around it.
    <EntityCardGrid gapClassName="gap-4">
      {cards.map((card) => (
        <MissingCard
          key={card.providerSceneId}
          card={card}
          provider={provider}
          selected={ticks.selectedIds.has(card.providerSceneId)}
          selecting={ticks.selectedIds.size > 0}
          onToggleSelect={(options) => {
            ticks.toggle(card.providerSceneId, options);
          }}
          lastPress={presses.get(card.providerSceneId)}
          inARun={runCovers(running, card.providerSceneId, narrowing)}
          onPress={onPress}
          setupReason={setupReason}
          coveLinks={coveLinks}
        />
      ))}
    </EntityCardGrid>
  );
}
