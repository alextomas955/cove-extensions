import type { ReactNode } from "react";
import { TriangleAlert } from "lucide-react";
import {
  HELPER_CLASS,
  HueText,
  StatusPill,
  StatusText,
  SUBTITLE_CLASS,
  VALUE_MONO_CLASS,
} from "@cove-extensions/ui-shared";

import type { MetadataSource, SetupCheckItem } from "../../wire";
import { Breakable } from "../../common/ui/Breakable";
import { PlaceSentence } from "../../common/ui/PlaceSentence";
import { StateGlyph } from "../../common/ui/StateGlyph";
import { SETUP_CHECK_NAME } from "../../common/ui/copy";
import { Disclosure } from "../Disclosure";
import { isDrawnAsFailed, sentenceFor } from "./setupStatus";
import { SETUP_FAILED, SETUP_WARNING, setupPassedChecks } from "./setupCopy";

export function PassedChecks({
  items,
  when,
}: Readonly<{ items: readonly SetupCheckItem[]; when: string }>) {
  return items.length === 0 ? null : (
    <Disclosure summary={setupPassedChecks(items.length, when)}>
      <ul className="list-none space-y-2">
        {items.map((item) => (
          <li key={keyOf(item)} className="flex min-w-0 items-center gap-2 text-sm">
            <HueText hue="green">
              <StateGlyph iconKey="check" className="h-4 w-4 shrink-0" />
            </HueText>
            <span className="text-foreground">{SETUP_CHECK_NAME[item.kind]}</span>
            <Subject item={item} />
          </li>
        ))}
      </ul>
    </Disclosure>
  );
}

// A check can hold one row per folder, so its kind alone does not key a row.
const keyOf = (item: SetupCheckItem) => `${item.kind}:${item.subject ?? ""}`;

export function CheckList({
  items,
  reasonOf,
}: Readonly<{ items: readonly SetupCheckItem[]; reasonOf: (item: SetupCheckItem) => ReactNode }>) {
  return items.length === 0 ? null : (
    <ul className="list-none space-y-3">
      {items.map((item) => (
        <li key={keyOf(item)} className="space-y-1">
          <div className="flex flex-wrap items-center gap-2">
            <CheckPill item={item} />
            <span className={SUBTITLE_CLASS}>{SETUP_CHECK_NAME[item.kind]}</span>
            <Subject item={item} />
          </div>
          {reasonOf(item)}
        </li>
      ))}
    </ul>
  );
}

function CheckPill({ item }: Readonly<{ item: SetupCheckItem }>) {
  if (isDrawnAsFailed(item)) {
    return (
      <StatusPill variant="red" shape="tag" icon={<StateGlyph iconKey="ban" />}>
        {SETUP_FAILED}
      </StatusPill>
    );
  }
  // A new Whisparr has this search off, and it can find enough without it.
  return item.state === "warning" && item.reason !== "titleSearchOff" ? (
    <StatusPill
      variant="amber"
      shape="tag"
      icon={<TriangleAlert className="h-3.5 w-3.5" aria-hidden="true" />}
    >
      {SETUP_WARNING}
    </StatusPill>
  ) : null;
}

/** @param failed whether this is the lead of a step that failed, which is drawn as a failure */
export function Reason({
  item,
  address,
  source,
  whisparrBase,
  failed,
}: Readonly<{
  item: SetupCheckItem;
  address: string;
  source: MetadataSource | null;
  whisparrBase: string;
  failed: boolean;
}>) {
  const sentence = sentenceFor(item, address, source);
  if (sentence === null) return null;
  const placed = <PlaceSentence sentence={sentence} whisparrBase={whisparrBase} />;
  return failed ? (
    <div className="flex items-start gap-2">
      <HueText hue="red">
        <StateGlyph iconKey="ban" className="mt-0.5 h-4 w-4 shrink-0" />
      </HueText>
      <p className="min-w-0 break-words">
        <StatusText kind="error" size="sm">
          {placed}
        </StatusText>
      </p>
    </div>
  ) : (
    <p className={HELPER_CLASS}>{placed}</p>
  );
}

function Subject({ item }: Readonly<{ item: SetupCheckItem }>) {
  return item.subject === null ? null : (
    <span className={`min-w-0 break-words ${VALUE_MONO_CLASS}`}>
      <Breakable text={item.subject} />
    </span>
  );
}
