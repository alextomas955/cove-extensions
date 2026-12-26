/**
 * The numbered steps of the setup: each done, current or upcoming. The current one holds what it
 * asks for.
 */
import type { ReactNode } from "react";
import { hueColor, SUBTITLE_CLASS, useLightScheme } from "@cove-extensions/ui-shared";

import { StateGlyph } from "../common/ui/StateGlyph";
import { SETUP_FAILED } from "../common/ui/copy";
import {
  SETUP_STEP_CHECKS,
  SETUP_STEP_CONNECT,
  SETUP_STEP_DONE,
  SETUP_STEP_WEBHOOK,
} from "./settingsCopy";
import type { SetupProgress, StepState } from "./setupStatusLogic";

const STEPS = [
  { key: "connect", title: SETUP_STEP_CONNECT },
  { key: "webhook", title: SETUP_STEP_WEBHOOK },
  { key: "checks", title: SETUP_STEP_CHECKS },
] as const;

type StepKey = (typeof STEPS)[number]["key"];

/**
 * The steps in order. Only the current step draws its lead and body, and only a done step its
 * detail.
 */
export function SetupSteps({
  steps,
  details = {},
  leads = {},
  ...bodies
}: Readonly<{
  steps: SetupProgress;
  details?: Partial<Record<StepKey, ReactNode>>;
  leads?: Partial<Record<StepKey, ReactNode>>;
  connect?: ReactNode;
  webhook?: ReactNode;
  checks?: ReactNode;
}>) {
  return (
    <ol className="list-none space-y-1">
      {STEPS.map(({ key, title }, index) => (
        <Step
          key={key}
          number={index + 1}
          title={title}
          state={steps[key]}
          failed={steps.currentFailed && steps[key] === "current"}
          detail={steps[key] === "done" ? details[key] : null}
          lead={steps[key] === "current" ? leads[key] : null}
        >
          {steps[key] === "current" && bodies[key]}
        </Step>
      ))}
    </ol>
  );
}

const MARKER_CLASS: Record<StepState, string> = {
  done: "bg-green-600 text-white",
  current: "bg-accent text-white",
  upcoming: "border border-border bg-card text-muted",
};

const FAILED_MARKER_CLASS = "border-2 bg-card";

const TITLE_CLASS: Record<StepState, string> = {
  done: "text-sm font-medium text-secondary",
  current: SUBTITLE_CLASS,
  upcoming: "text-sm font-medium text-muted",
};

function Step({
  number,
  title,
  state,
  failed,
  detail,
  lead,
  children,
}: Readonly<{
  number: number;
  title: string;
  state: StepState;
  failed: boolean;
  detail: ReactNode;
  lead: ReactNode;
  children: ReactNode;
}>) {
  const current = state === "current";
  const failedColor = hueColor("red", useLightScheme());
  return (
    <li
      aria-current={current ? "step" : undefined}
      className={`flex items-start gap-3 rounded-xl px-3 ${
        current ? "border border-border bg-card py-3" : "py-1"
      }`}
    >
      <span
        className={`flex h-7 w-7 shrink-0 items-center justify-center rounded-full text-sm font-semibold ${failed ? FAILED_MARKER_CLASS : MARKER_CLASS[state]}`}
        style={failed ? { color: failedColor, borderColor: failedColor } : undefined}
      >
        {state === "done" && (
          <>
            <StateGlyph iconKey="check" />
            <span className="sr-only">{SETUP_STEP_DONE}</span>
          </>
        )}
        {state !== "done" && number}
        {failed && <span className="sr-only">{SETUP_FAILED}</span>}
      </span>
      <div className="min-w-0 flex-1 space-y-3">
        <div>
          <div className="flex flex-wrap items-baseline gap-x-2">
            <h4 className={`leading-7 ${TITLE_CLASS[state]}`}>{title}</h4>
            {detail}
          </div>
          {lead}
        </div>
        {children}
      </div>
    </li>
  );
}
