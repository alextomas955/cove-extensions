// @vitest-environment jsdom
import { test, expect, afterEach } from "vitest";
import { act, render, screen, cleanup } from "@testing-library/react";

import { StatusPill, StatusText } from "./feedback";

afterEach(() => {
  cleanup();
  delete document.documentElement.dataset.colorScheme;
});

// The MutationObserver that reports the switch delivers in a microtask.
async function switchToLight() {
  await act(async () => {
    document.documentElement.dataset.colorScheme = "light";
    await Promise.resolve();
  });
}

test("a warning darkens toward the theme's foreground when Cove switches to a light theme", async () => {
  render(<StatusText kind="warning">Whisparr has no download client.</StatusText>);
  const warning = screen.getByText("Whisparr has no download client.");
  expect(warning.style.color).toBe("var(--color-amber-400)");

  await switchToLight();

  expect(warning.style.color).toBe(
    "color-mix(in oklab, var(--color-amber-400) 35%, var(--color-foreground))",
  );
});

// Cove's dark red fill reads as a dark field on a light surface, under text that is now dark too.
test("a red pill under a light theme takes a light tint behind its darkened text", () => {
  document.documentElement.dataset.colorScheme = "light";
  render(<StatusPill variant="red">Failed</StatusPill>);
  const pill = screen.getByText("Failed");

  expect(pill.style.color).toBe(
    "color-mix(in oklab, var(--color-red-400) 35%, var(--color-foreground))",
  );
  expect(pill.style.backgroundColor).toBe(
    "color-mix(in oklab, var(--color-red-400) 10%, transparent)",
  );
});
