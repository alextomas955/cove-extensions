/** Where a test looks for the Whisparr menu's panel. */
import { screen } from "@testing-library/react";

/** The panel around the open menu, which is drawn straight into the document's body. */
export function choicePanel(): HTMLElement {
  const panel = screen.getByRole("menu").closest<HTMLElement>("body > *");
  if (panel === null) throw new Error("the menu has no panel");
  return panel;
}
