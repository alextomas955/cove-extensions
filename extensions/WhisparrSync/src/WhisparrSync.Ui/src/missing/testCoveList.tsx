/**
 * The parts of Cove's shared module that the Missing tab draws, for
 * `vi.mock("@cove/runtime/components")`.
 */
import { useCallback, useEffect, useState, type ReactNode } from "react";
import type * as Host from "@cove/runtime/components";
import { vi } from "vitest";

export const { ConfirmDialog, EditModal, formatFileSize } = await vi.importActual<typeof Host>(
  "@cove/runtime/components",
);

export const CoverImage = () => null;

export const navigateToUrl = () => true;

export const EntityCardGrid = ({ children }: { children: ReactNode }) => children;

// Cove's list page as far as this tab depends on it. It draws nothing in place of the list while it
// loads and after it failed. A list that got shorter is moved to its last page, and no page is
// turned while the count is pending.
export const ListPage: typeof Host.ListPage = ({
  title,
  filter,
  onFilterChange,
  totalCount,
  isLoading = false,
  summaryLoading = false,
  totalCountPending = false,
  error,
  children,
  sortOptions = [],
  criteriaDefinitions = [],
  customFilterSections = [],
  objectFilter = {},
  onObjectFilterChange,
  selectedIds = new Set(),
  onSelectAll,
  onInvertSelection,
  onSelectNone,
  selectAllLabel,
  selectionActions,
  selectionMetadata,
  renderOperations,
}) => {
  const { page = 1, perPage = 1 } = filter;
  const lastPage = Math.max(1, Math.ceil(totalCount / perPage));
  const settled = !isLoading && error == null;
  useEffect(() => {
    if (settled && !totalCountPending && page > lastPage)
      onFilterChange({ ...filter, page: lastPage });
  });

  let count = settled ? `${String(totalCount)} in all` : "Unavailable";
  if (isLoading || summaryLoading) count = "Loading…";

  return (
    <section aria-label={title}>
      <span>{count}</span>
      <input
        aria-label="Search list"
        defaultValue={filter.q}
        onBlur={(event) =>
          onFilterChange({ ...filter, q: event.target.value || undefined, page: 1 })
        }
      />
      <select
        aria-label="Primary sort"
        value={filter.sort}
        onChange={(event) => onFilterChange({ ...filter, sort: event.target.value, page: 1 })}
      >
        {sortOptions.map(({ value, label }) => (
          <option key={value} value={value}>
            {label}
          </option>
        ))}
      </select>
      {criteriaDefinitions
        .filter(({ filterKey }) => filterKey in objectFilter)
        .map(({ filterKey, label }) => (
          <button
            key={filterKey}
            type="button"
            aria-label={`Remove filter: ${label}`}
            onClick={() => {
              // Cove reports a filter change and then a move to the first page, as two calls.
              onObjectFilterChange?.(
                Object.fromEntries(
                  Object.entries(objectFilter).filter(([key]) => key !== filterKey),
                ),
              );
              onFilterChange({ ...filter, page: 1 });
            }}
          />
        ))}
      {customFilterSections.map((section) => (
        <CustomFilter
          key={section.id}
          section={section}
          applied={objectFilter[section.filterKey]}
          onApply={(value) => {
            onObjectFilterChange?.({ ...objectFilter, [section.filterKey]: value });
            onFilterChange({ ...filter, page: 1 });
          }}
        />
      ))}
      {renderOperations?.()}
      {selectedIds.size === 0 ? null : (
        <div // NOSONAR
          role="group"
          aria-label="Selection actions"
        >
          <div>
            <span>{selectedIds.size} selected</span>
            {selectionMetadata}
          </div>
          <button type="button" onClick={onSelectAll}>
            {selectAllLabel}
          </button>
          <button type="button" onClick={onInvertSelection}>
            Invert
          </button>
          <button type="button" onClick={onSelectNone}>
            Deselect all
          </button>
          {selectionActions}
        </div>
      )}
      {settled && lastPage > 1 ? (
        <button
          type="button"
          onClick={() => {
            if (!totalCountPending) onFilterChange({ ...filter, page: page + 1 });
          }}
        >
          Next page
        </button>
      ) : null}
      {settled ? children : null}
    </section>
  );
};

// Cove holds a changed filter as a draft until Apply.
function CustomFilter({
  section,
  applied,
  onApply,
}: Readonly<{
  section: Host.FilterDialogCustomSection;
  applied: unknown;
  onApply: (value: unknown) => void;
}>) {
  const [draft, setDraft] = useState(applied);
  return (
    <>
      {section.isActive(applied) && (
        <span>{`${section.label}: ${section.summarize?.(applied) ?? ""}`}</span>
      )}
      <div // NOSONAR
        role="dialog"
        aria-label="Filters"
      >
        {section.renderEditor(draft ?? section.defaultValue, setDraft)}
        <button type="button" onClick={() => onApply(draft)}>
          Apply
        </button>
      </div>
    </>
  );
}

// Cove's own range selection is not modelled.
export function useMultiSelect(
  items: readonly { readonly id: string }[],
  { preserveOnItemsChange = false, resetKey = "" } = {},
) {
  const [selectedIds, setSelectedIds] = useState<ReadonlySet<string>>(new Set());
  const listed = preserveOnItemsChange ? "" : items.map(({ id }) => id).join();
  const key = `${resetKey} ${listed}`;
  const [tracked, setTracked] = useState(key);
  if (tracked !== key) {
    setTracked(key);
    setSelectedIds(new Set());
  }
  return {
    selectedIds,
    toggle: (id: string) => setSelectedIds(new Set([...selectedIds, id])),
    selectIds: useCallback((ids: Iterable<string>) => setSelectedIds(new Set(ids)), []),
    selectNone: useCallback(() => setSelectedIds(new Set()), []),
  };
}
