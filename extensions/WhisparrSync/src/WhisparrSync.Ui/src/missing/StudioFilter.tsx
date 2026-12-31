import { useEffect, useId, useRef, useState, type KeyboardEvent } from "react";
import { Check, Search } from "lucide-react";
import type { FilterDialogCustomSection } from "@cove/runtime/components";

import type { MissingFacetMenu, MissingFacetValue } from "../wire";
import { noStudioHasName, STUDIO_LIST, STUDIO_SEARCH, studiosShown } from "./missingCopy";
import { criterionOf, STUDIO, valueOf } from "./missingFindFilter";
import type { MissingView } from "./missingView";

// The server joins the ids of the studios with one name. A saved link can have fewer of them.
function covers({ value }: MissingFacetValue, chosen: string): boolean {
  const ids = new Set(chosen.split(","));
  return value.split(",").some((id) => ids.has(id));
}

/** Without case and accents. */
function plain(name: string): string {
  return name.toLowerCase().normalize("NFD").replace(/\p{M}/gu, "");
}

/**
 * The Studio entry of Cove's filter dialog, or none where the list offers no studio. Cove's own
 * criterion for a fixed set of values is a menu that cannot be searched, and its searchable one
 * lists the studios in the library.
 */
export function studioSections(
  menus: readonly MissingFacetMenu[],
  filters: MissingView["filters"],
): FilterDialogCustomSection[] {
  const menu = menus.find(({ key }) => key === STUDIO);
  if (menu === undefined && !filters[STUDIO]) return [];
  const studios = menu?.values ?? [];

  return [
    {
      id: STUDIO,
      label: menu?.label ?? "Studio",
      filterKey: STUDIO,
      defaultValue: criterionOf(""),
      isActive: (criterion) => valueOf(criterion) !== "",
      summarize: (criterion) => {
        const chosen = valueOf(criterion);
        return `= ${studios.find((studio) => covers(studio, chosen))?.label ?? chosen}`;
      },
      renderEditor: (criterion, onChange) => (
        <StudioFilter
          label={menu?.label ?? "Studio"}
          studios={studios}
          chosen={valueOf(criterion)}
          onChoose={(studio) => onChange(criterionOf(studio))}
        />
      ),
    },
  ];
}

function StudioFilter({
  label,
  studios,
  chosen,
  onChoose,
}: Readonly<{
  label: string;
  studios: readonly MissingFacetValue[];
  /** Empty for none. */
  chosen: string;
  onChoose: (studio: string) => void;
}>) {
  const id = useId();
  const [typed, setTyped] = useState("");
  const [active, setActive] = useState<number | null>(null);
  const list = useRef<HTMLDivElement>(null);

  const needle = plain(typed.trim());
  const matches = studios.filter(({ label: name }) => plain(name).includes(needle));
  const narrowed = needle !== "";

  useEffect(() => {
    if (!narrowed) {
      list.current?.querySelector('[aria-selected="true"]')?.scrollIntoView({ block: "center" });
    }
  }, [narrowed]);

  useEffect(() => {
    if (active !== null) list.current?.children[active]?.scrollIntoView({ block: "nearest" });
  }, [active]);

  const choose = (studio: string) => {
    onChoose(studio);
    setTyped("");
    setActive(null);
  };

  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === "ArrowDown" || event.key === "ArrowUp") {
      event.preventDefault();
      const from = active ?? matches.findIndex((studio) => covers(studio, chosen));
      const to = from + (event.key === "ArrowDown" ? 1 : -1);
      if (matches.length > 0) setActive(Math.min(Math.max(to, 0), matches.length - 1));
      return;
    }
    // Cove applies the dialog on Enter with Ctrl or Cmd.
    if (event.key !== "Enter" || event.ctrlKey || event.metaKey || active === null) return;
    const studio = matches.at(active);
    if (studio === undefined) return;
    event.preventDefault();
    choose(studio.value);
  };

  return (
    <div className="flex min-h-0 flex-1 flex-col gap-2">
      <label htmlFor={`${id}-input`} className="text-sm font-medium text-secondary">
        {label}
      </label>
      <div className="relative">
        <Search
          className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted"
          aria-hidden="true"
        />
        <input
          id={`${id}-input`}
          type="text"
          role="combobox"
          autoComplete="off"
          aria-autocomplete="list"
          aria-expanded="true"
          aria-controls={`${id}-list`}
          aria-describedby={`${id}-count`}
          aria-activedescendant={
            active !== null && active < matches.length ? `${id}-${String(active)}` : undefined
          }
          placeholder={STUDIO_SEARCH}
          value={typed}
          onChange={(event) => {
            setTyped(event.target.value);
            setActive(event.target.value.trim() === "" ? null : 0);
          }}
          onKeyDown={onKeyDown}
          className="min-h-11 w-full rounded-lg border border-border bg-input py-2 pl-10 pr-3 text-base text-foreground placeholder:text-muted focus:border-accent focus:outline-none md:text-sm"
        />
      </div>
      <output id={`${id}-count`} className="block text-xs text-secondary">
        {studiosShown(narrowed ? matches.length : null, studios.length)}
      </output>
      <div
        ref={list}
        id={`${id}-list`}
        role="listbox"
        aria-label={STUDIO_LIST}
        // Browsers stop at a list that scrolls when the user presses Tab. The search box has the keys.
        tabIndex={-1}
        // A press on a studio leaves the focus in the search box, so the keys go on working.
        onMouseDown={(event) => event.preventDefault()}
        className="min-h-0 shrink overflow-y-auto overscroll-contain rounded-lg border border-border bg-input"
      >
        {matches.map((studio, index) => (
          // The search box has the combobox role and handles the keys. An option never has the focus.
          <div // NOSONAR
            key={studio.value}
            id={`${id}-${String(index)}`}
            role="option"
            aria-selected={covers(studio, chosen)}
            onClick={() => choose(studio.value)}
            className={`flex min-h-11 w-full cursor-pointer items-center gap-2 px-3 text-sm text-foreground ${optionLook(index === active, covers(studio, chosen))}`}
          >
            <span className="flex h-4 w-4 shrink-0 text-accent">
              {covers(studio, chosen) && <Check className="h-4 w-4" aria-hidden="true" />}
            </span>
            <span className="min-w-0 flex-1 truncate">{studio.label}</span>
          </div>
        ))}
        {narrowed && matches.length === 0 && (
          <p className="px-3 py-3 text-sm text-secondary">{noStudioHasName(typed.trim())}</p>
        )}
      </div>
    </div>
  );
}

function optionLook(isActive: boolean, isChosen: boolean): string {
  if (isActive) return "bg-accent/15 ring-1 ring-inset ring-accent";
  return isChosen ? "bg-accent/15" : "";
}
