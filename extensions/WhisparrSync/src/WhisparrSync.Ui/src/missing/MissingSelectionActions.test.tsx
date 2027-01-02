// @vitest-environment jsdom
import { expect, test } from "vitest";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { VERB_LABEL, WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import { MissingSelectionActions } from "./MissingSelectionActions";
import type { MissingRun } from "./missingRun";

type ActionsProps = Parameters<typeof MissingSelectionActions>[0];

function markIn(element: Element): string {
  const classes = element.querySelector("svg")?.getAttribute("class") ?? "";
  return classes.split(" ").find((one) => one.startsWith("lucide-")) ?? "no mark";
}

function actionsOver({
  setupReason = null,
  onSend = () => undefined,
  downloadsPaused = false,
  onSearchPressed = () => undefined,
  selectedCount = 1,
  running = null,
  showsExcluded = false,
}: Partial<ActionsProps> = {}) {
  render(
    <MissingSelectionActions
      selectedCount={selectedCount}
      running={running}
      onSend={onSend}
      downloadsPaused={downloadsPaused}
      onSearchPressed={onSearchPressed}
      showsExcluded={showsExcluded}
      setupReason={setupReason}
    />,
  );
}

// Read from the shared table, so the test fails when a surface stops using it.
function tableMark(verb: "monitor" | "unmonitor"): string {
  const Glyph = VERB_GLYPH[verb];
  const { container } = render(<Glyph className="h-4 w-4" />);
  return markIn(container);
}

// A spinner on all three verbs would read as three runs.
test.each<[string, MissingRun, readonly string[]]>([
  [
    "the ticked scenes spins only the verb that was pressed",
    { kind: "scenes", verb: "monitor", providerSceneIds: ["scene-a"] },
    [VERB_LABEL.monitor],
  ],
  [
    "the whole list, which was not started here, spins none",
    { kind: "everything", verb: "monitor", narrowing: { q: "", filters: {} } },
    [],
  ],
])("a run over %s", (_, running, spinning) => {
  actionsOver({ running });

  const marks = [VERB_LABEL.monitor, VERB_LABEL.unmonitor].map((label) => [
    label,
    markIn(screen.getByRole("button", { name: `${label}. ${WAITING_FOR_WHISPARR}` })),
  ]);
  expect(marks).toEqual([
    [
      VERB_LABEL.monitor,
      spinning.length === 0
        ? tableMark("monitor")
        : expect.not.stringMatching(tableMark("monitor")),
    ],
    [VERB_LABEL.unmonitor, tableMark("unmonitor")],
  ]);
});

test.each([
  {
    verb: "monitor" as const,
    title: "Monitor 3 scenes",
    message: "Whisparr downloads each scene when your indexers have it.",
  },
  {
    verb: "search" as const,
    title: "Search 3 scenes",
    message: "Only scenes already in Whisparr are searched. Whisparr downloads what it finds.",
  },
  {
    verb: "exclude" as const,
    title: "Exclude 3 scenes",
    message: "Whisparr stops monitoring these scenes",
  },
])(
  "$verb states the count and what it does, and sends only once confirmed",
  async ({ verb, title, message }) => {
    const user = userEvent.setup();
    const sent: string[] = [];
    actionsOver({ onSend: (one) => sent.push(one), selectedCount: 3 });

    await user.click(screen.getByRole("button", { name: VERB_LABEL[verb] }));

    const dialog = await screen.findByRole("dialog", { name: title });
    expect(dialog.textContent).toContain(message);
    expect(sent).toEqual([]);

    await user.click(within(dialog).getByRole("button", { name: VERB_LABEL[verb] }));
    expect(sent).toEqual([verb]);
    expect(screen.queryByRole("dialog")).toBeNull();
  },
);

test("the excluded scenes offer Remove exclusion alone, which is sent without a confirmation", async () => {
  const sent: string[] = [];
  actionsOver({ showsExcluded: true, onSend: (one) => sent.push(one) });

  expect(screen.getAllByRole("button").map((button) => button.textContent)).toEqual([
    "Remove exclusion",
  ]);
  await userEvent.setup().click(screen.getByRole("button", { name: "Remove exclusion" }));

  expect(sent).toEqual(["removeExclusion"]);
  expect(screen.queryByRole("dialog")).toBeNull();
});

test("cancelling the search confirmation sends nothing", async () => {
  const user = userEvent.setup();
  let searched = 0;
  actionsOver({
    onSend: () => {
      searched++;
    },
  });

  await user.click(screen.getByRole("button", { name: VERB_LABEL.search }));
  await user.click(
    within(await screen.findByRole("dialog", { name: "Search 1 scene" })).getByRole("button", {
      name: "Cancel",
    }),
  );

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(searched).toBe(0);
});

test("every verb is unavailable while a setup check fails, and names that reason", async () => {
  const user = userEvent.setup();
  const reason =
    "Whisparr Sync setup is not finished. Fix the Import webhook check in Settings → Extensions → Whisparr Sync.";
  let pressed = 0;
  actionsOver({
    setupReason: reason,
    onSend: () => {
      pressed++;
    },
  });

  const verbs = ["Monitor", "Search", "Unmonitor", "Exclude"];
  expect(screen.getAllByRole("button").map((button) => button.textContent)).toEqual(verbs);
  for (const verb of verbs) {
    const control = screen.getByRole("button", { name: `${verb}. ${reason}` });
    expect(control.getAttribute("aria-disabled"), verb).toBe("true");
    expect(control.title, verb).toBe(`${verb}. ${reason}`);
  }
  await user.click(screen.getByRole("button", { name: `${VERB_LABEL.monitor}. ${reason}` }));
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(pressed).toBe(0);
});
