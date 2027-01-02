import { EntityCardGrid } from "@cove/runtime/components";

import type { MissingCard as MissingCardView } from "../wire";
import { MissingCard } from "./MissingCard";
import type { CardPress } from "./cardContent";
import { runCovers, type MissingRun, type RunNarrowing } from "./missingRun";
import type { CardReleases, ChooseRelease } from "./releaseChoice";
import type { PressCard, PressCardAnyway, RemoveDownloads } from "./useCardPresses";
import type { Ticks } from "./useTicks";

export function MissingGrid({
  cards,
  provider,
  ticks,
  presses,
  running,
  narrowing,
  onPress,
  onPressAnyway,
  onRemoveDownloads,
  releasesOf,
  onChooseRelease,
  canResume,
  canReviewDownloads,
  setupReason,
}: Readonly<{
  cards: readonly MissingCardView[];
  provider: string;
  ticks: Ticks;
  /** By the scene's identifier at the source. */
  presses: ReadonlyMap<string, CardPress>;
  running: MissingRun | null;
  narrowing: RunNarrowing;
  onPress: PressCard;
  onPressAnyway: PressCardAnyway;
  onRemoveDownloads: RemoveDownloads;
  /** The studio or the performer that the tab is about. */
  releasesOf: Pick<CardReleases, "kind" | "coveId">;
  onChooseRelease: ChooseRelease;
  /** Whether the account can resume paused downloads. */
  canResume: boolean;
  /** Whether the account can open the list of the downloads that wait for the user. */
  canReviewDownloads: boolean;
  setupReason: string | null;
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
          onToggleSelect={(options) => ticks.toggle(card.providerSceneId, options)}
          lastPress={presses.get(card.providerSceneId)}
          inARun={runCovers(running, card.providerSceneId, narrowing)}
          onPress={onPress}
          onPressAnyway={onPressAnyway}
          onRemoveDownloads={onRemoveDownloads}
          releasesOf={releasesOf}
          onChooseRelease={onChooseRelease}
          canResume={canResume}
          canReviewDownloads={canReviewDownloads}
          setupReason={setupReason}
        />
      ))}
    </EntityCardGrid>
  );
}
