/** Where a test looks for the Whisparr menu's panel. */
import { screen } from "@testing-library/react";

/** The panel around `menu`, which is drawn straight into the document's body. */
export function choicePanel(menu: HTMLElement = screen.getByRole("menu")): HTMLElement {
  const panel = menu.closest<HTMLElement>("body > *");
  if (panel === null) throw new Error("the menu has no panel");
  return panel;
}
