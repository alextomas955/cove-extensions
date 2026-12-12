/**
 * The setup checklist: one row per check, saying whether it passed and, where it failed or warns,
 * what to change. Cove sends nothing to Whisparr while a row fails, so this section comes first.
 */
import { SectionCard, Spinner, StatusPill, StatusText } from "@cove-extensions/ui-shared";

import type { SetupCheckItem, SetupCheckState } from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { DisabledControl } from "../common/ui/DisabledControl";
import { StateGlyph, type GlyphKey } from "../common/ui/StateGlyph";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import {
  READ_IS_STALE,
  SETUP_CHECK_AGAIN,
  SETUP_CHECK_AGAIN_FAILED,
  SETUP_CHECK_NAME,
  SETUP_CHECK_NOT_RUN,
  SETUP_COULD_NOT_BE_READ,
  SETUP_DESCRIPTION,
  SETUP_FAILURE,
  SETUP_IS_BEING_CHECKED,
  SETUP_READY,
  SETUP_READY_WITH_WARNINGS,
  SETUP_ROOT_AWAITS_A_SCANNED_VIDEO,
  SETUP_ROOT_NEEDS_A_STATED_PATH,
  SETUP_STATE_LABEL,
  SETUP_TITLE,
} from "../common/ui/copy";
import { REFUSAL_SENTENCES } from "./folderAgreementLogic";
import type { UseSetupCheck } from "./useSetupCheck";

// A tint and a mark, never a tint alone, as on every other status pill the product draws.
const PILL_FACE: Record<
  SetupCheckState,
  { variant: "green" | "red" | "amber" | "gray"; glyph: GlyphKey }
> = {
  passed: { variant: "green", glyph: "check" },
  failed: { variant: "red", glyph: "circleAlert" },
  warning: { variant: "amber", glyph: "circleAlert" },
  notRun: { variant: "gray", glyph: "circleDashed" },
};

const SENTENCE_KIND: Record<SetupCheckState, "error" | "warning" | "muted"> = {
  passed: "muted",
  failed: "error",
  warning: "warning",
  notRun: "muted",
};

// What a row says under its name, or null for a check that passed.
function sentenceFor(item: SetupCheckItem): string | null {
  if (item.state === "notRun") return SETUP_CHECK_NOT_RUN;
  if (item.state === "passed" || item.reason === null) return null;
  if (item.agreement === null) return SETUP_FAILURE[item.reason];
  if (item.agreement === "noFileToProbeWith") return SETUP_ROOT_AWAITS_A_SCANNED_VIDEO;
  // A library path's own reading explains the root, so the folder section lists that path.
  return [SETUP_ROOT_NEEDS_A_STATED_PATH, REFUSAL_SENTENCES[item.agreement]].join(" ");
}

export function SetupChecklistSection({ setup }: Readonly<{ setup: UseSetupCheck }>) {
  const { view } = setup;

  return (
    <SectionCard title={SETUP_TITLE} description={SETUP_DESCRIPTION}>
      <div className="space-y-3">
        <AsyncRegion
          state={deriveAsyncRegionState(setup.read)}
          reading={<StatusText kind="muted">{SETUP_IS_BEING_CHECKED}</StatusText>}
          outageNotice={<StatusText kind="error">{READ_IS_STALE}</StatusText>}
          content={
            view === null ? null : (
              <>
                {view.ready ? <ReadyLine items={view.items} /> : null}
                <ul className="list-none space-y-2">
                  {view.items.map((item, index) => (
                    // A check about the instance as a whole has no subject, and a check can hold
                    // one row per folder, so neither alone keys a row.
                    <Row key={`${item.kind}:${item.subject ?? String(index)}`} item={item} />
                  ))}
                </ul>
              </>
            )
          }
          // Unreachable: every answer carries the checks. Given the failed node so that reaching it
          // states something.
          empty={<StatusText kind="error">{SETUP_COULD_NOT_BE_READ}</StatusText>}
          failed={<StatusText kind="error">{SETUP_COULD_NOT_BE_READ}</StatusText>}
        />

        <div className="flex flex-wrap items-center gap-3" aria-busy={setup.checking}>
          <DisabledControl
            name={SETUP_CHECK_AGAIN}
            variant="ghost"
            reason={setup.checking ? SETUP_IS_BEING_CHECKED : null}
            onClick={setup.checkAgain}
          />
          {setup.checking ? <Spinner /> : null}
          {/* With no result on screen, the failed read's own sentence already says so. */}
          {setup.checkFailed && setup.view !== null ? (
            <StatusText kind="error">{SETUP_CHECK_AGAIN_FAILED}</StatusText>
          ) : null}
        </div>
      </div>
    </SectionCard>
  );
}

function ReadyLine({ items }: Readonly<{ items: readonly SetupCheckItem[] }>) {
  return items.some((item) => item.state === "warning") ? (
    <StatusText kind="warning">{SETUP_READY_WITH_WARNINGS}</StatusText>
  ) : (
    <StatusText kind="success">{SETUP_READY}</StatusText>
  );
}

function Row({ item }: Readonly<{ item: SetupCheckItem }>) {
  const face = PILL_FACE[item.state];
  const sentence = sentenceFor(item);

  return (
    <li className="space-y-1 rounded-xl border border-border bg-card px-3 py-2">
      <div className="flex flex-wrap items-center gap-2">
        <StatusPill variant={face.variant} shape="tag" icon={<StateGlyph iconKey={face.glyph} />}>
          {SETUP_STATE_LABEL[item.state]}
        </StatusPill>
        <span className="text-sm text-foreground">{SETUP_CHECK_NAME[item.kind]}</span>
        {item.subject === null ? null : (
          <span className="font-mono text-sm text-primary">{item.subject}</span>
        )}
      </div>
      {sentence === null ? null : (
        <StatusText kind={SENTENCE_KIND[item.state]}>{sentence}</StatusText>
      )}
    </li>
  );
}
