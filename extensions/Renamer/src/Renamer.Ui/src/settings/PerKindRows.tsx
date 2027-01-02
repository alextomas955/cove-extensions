/** A kind with no stored entry follows the default. */
import type { SetOption } from "./useRenamerOptions";
import type { ReactNode } from "react";

import { Button, GROUPED_BUTTON_CLASS, StatusText } from "@cove-extensions/ui-shared";

import { DestinationField } from "./DestinationField";
import { kindSettings, kindsSummary, nextKinds } from "./kindSettings";
import {
  KIND_LABELS,
  NO_DESTINATION,
  RENAMABLE_KINDS,
  type Destination,
  type LibraryPathsState,
  type RenamableKind,
  type RenamerOptions,
} from "./options";

interface PerKindRowsProps {
  options: RenamerOptions;
  set: SetOption;
  library: LibraryPathsState;
}

export function PerKindRows({ options, set, library }: Readonly<PerKindRowsProps>) {
  const update = (kind: RenamableKind, enabled: boolean, destination: Destination | null) =>
    set("kinds", nextKinds(options.kinds, kind, enabled, destination));

  const { excluded, ownFolder } = kindsSummary(options.kinds);

  return (
    <div className="space-y-2">
      <div className="flex flex-wrap items-baseline gap-3">
        <span className="text-sm font-semibold text-foreground">Per kind</span>
        <span className="text-xs text-secondary">
          {excluded === 0 && ownFolder === 0
            ? `All ${RENAMABLE_KINDS.length} kinds follow this default.`
            : `${excluded} excluded · ${ownFolder} with their own folder`}
        </span>
      </div>

      <div className="divide-y divide-border rounded-xl border border-border">
        {RENAMABLE_KINDS.map((kind) => {
          const { enabled, destination } = kindSettings(options.kinds, kind);
          const followsDefault = enabled && destination === null;

          let state: ReactNode = null;
          if (!enabled) {
            state = <StatusText kind="warning">Not renamed</StatusText>;
          } else if (destination === null) {
            state = <StatusText kind="muted">Follows the default</StatusText>;
          }

          return (
            <fieldset
              key={kind}
              aria-label={KIND_LABELS[kind]}
              className="flex min-w-0 flex-wrap items-center gap-4 px-4 py-3"
            >
              <span
                className="w-32 shrink-0 text-sm font-medium text-foreground"
                style={{ maxWidth: "35%" }}
              >
                {KIND_LABELS[kind]}
              </span>
              {state === null ? null : <div className="min-w-0 flex-1">{state}</div>}
              <div className="order-2 flex w-full shrink-0 gap-2 sm:order-none sm:ml-auto sm:w-auto">
                {/* Disabled while the kind is excluded, because going back to the default would
                    start renaming it. */}
                <Button
                  variant="ghost"
                  className={GROUPED_BUTTON_CLASS}
                  disabled={!enabled}
                  onClick={() => update(kind, true, followsDefault ? { ...NO_DESTINATION } : null)}
                >
                  {followsDefault ? "Own folder" : "Use default"}
                </Button>
                {/* Excluding keeps the kind's folder, for when the kind is included again. */}
                <Button
                  variant="ghost"
                  className={GROUPED_BUTTON_CLASS}
                  onClick={() => update(kind, !enabled, destination)}
                >
                  {enabled ? "Exclude" : "Include"}
                </Button>
              </div>
              {/* On a line of its own, because beside the buttons a template has no room. */}
              {enabled && destination !== null ? (
                <div className="order-1 min-w-full flex-1 sm:order-none">
                  <DestinationField
                    value={destination}
                    onChange={(v) => update(kind, enabled, v)}
                    library={library}
                    label={`${KIND_LABELS[kind]} folder template`}
                  />
                </div>
              ) : null}
            </fieldset>
          );
        })}
      </div>
    </div>
  );
}
