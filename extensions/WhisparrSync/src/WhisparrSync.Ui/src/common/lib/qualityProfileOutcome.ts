import type { QualityProfileChoice } from "../../wire";
import { PROFILE_REFUSED, profileChanged, profileGone } from "../ui/copy";
import type { Outcome } from "../ui/OutcomeLine";
import { describeRefusal, type Refused } from "./refusalLogic";

/**
 * @param use what Whisparr uses the profile for
 * @returns null where the read after the change already shows why it was refused
 */
export function qualityProfileOutcome(
  { name }: QualityProfileChoice,
  refusal: Refused,
  about: Parameters<typeof describeRefusal>[1],
  use: string,
): Outcome | null {
  if (refusal.kind === "none") return { mark: "done", sentence: profileChanged(name, use) };
  const sentence = refusalSentence(name, refusal, about);
  return sentence === null ? null : { mark: "problem", sentence };
}

function refusalSentence(
  name: string,
  refusal: Refused,
  about: Parameters<typeof describeRefusal>[1],
): string | null {
  switch (refusal.kind) {
    case "chosenQualityProfileGone":
      return profileGone(name);
    case "instanceRefused":
      return PROFILE_REFUSED;
    default:
      return describeRefusal(refusal, about, "action");
  }
}
