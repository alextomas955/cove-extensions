/** Whisparr's quality profiles, to choose one for a studio, a performer or a scene. */
import type { ComponentProps } from "react";

import type { QualityProfileOffer } from "../../wire";
import { useQualityProfiles, type QualityProfiles } from "../lib/useQualityProfiles";
import { ChoiceOverlay, type ChoiceNotice, type ChoiceRow } from "./ChoiceOverlay";
import {
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  profileUpgrades,
  QUALITY_PROFILE,
  QUALITY_PROFILES_NOT_READ,
  WAITING_FOR_WHISPARR,
} from "./copy";
import { noticeTextOf } from "./Notice";

type ProfileRow = ChoiceRow & { readonly profile: QualityProfileOffer };

function noticeFor({ offered, reading }: QualityProfiles): ChoiceNotice | null {
  if (offered !== null && offered.length > 0) return null;
  if (reading) return { kind: "line", mark: "busy", sentence: WAITING_FOR_WHISPARR };
  return {
    kind: "box",
    tone: "problem",
    text: noticeTextOf(
      offered === null ? QUALITY_PROFILES_NOT_READ : INSTANCE_OFFERS_NO_QUALITY_PROFILE,
    ),
  };
}

export function QualityProfilePanel({
  explanation,
  chosenId,
  anchor,
  onChoose,
}: Readonly<{
  /** What Whisparr uses the profile for. */
  explanation: string;
  /** The profile in Whisparr now. */
  chosenId: number | null;
  anchor: ComponentProps<typeof ChoiceOverlay>["anchor"];
  /** Null when the user leaves without another choice. */
  onChoose: (profile: QualityProfileOffer | null) => void;
}>) {
  const profiles = useQualityProfiles(true);
  const notRead = profiles.offered === null && !profiles.reading;

  return (
    <ChoiceOverlay<ProfileRow>
      name={QUALITY_PROFILE}
      rows={(profiles.offered ?? []).map((profile) => ({
        key: String(profile.id),
        label: profile.name,
        detail: profileUpgrades(profile.cutoffName),
        checked: profile.id === chosenId,
        profile,
      }))}
      notice={noticeFor(profiles)}
      tryAgain={notRead ? { reason: null, onPress: profiles.readAgain } : null}
      anchor={anchor}
      onChoose={(row) => onChoose(row === null || row.profile.id === chosenId ? null : row.profile)}
    >
      <p className="text-sm font-medium text-foreground">{QUALITY_PROFILE}</p>
      {!notRead && <p className="text-xs text-secondary">{explanation}</p>}
    </ChoiceOverlay>
  );
}
