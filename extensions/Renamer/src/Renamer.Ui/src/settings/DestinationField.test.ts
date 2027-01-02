// @vitest-environment jsdom
import { test, expect, afterEach } from "vitest";
import { createElement } from "react";
import { render, screen, cleanup } from "@testing-library/react";

import { DestinationField } from "./DestinationField";
import { CONTAINING_ROOT, type Destination, type LibraryPathsState } from "./options";

const TYPED_PATH = "D:/Media/Studio";

const HINT = /^Enter folder names, not a full path/;

afterEach(cleanup);

function renderField(library: LibraryPathsState, template = TYPED_PATH) {
  const value: Destination = { root: CONTAINING_ROOT, template };
  render(
    createElement(DestinationField, { value, onChange: () => undefined, library, label: "Folder" }),
  );

  return {
    hint: screen.queryByText(HINT)?.textContent ?? null,
    hasPicker: screen.queryByRole("combobox", { name: "Library path" }) !== null,
  };
}

test("with no root picker on screen the hint still warns, without sending the user to one", () => {
  const field = renderField({ paths: [], loading: false, failed: false });

  expect(field.hasPicker).toBe(false);
  expect(field.hint).toMatch(/becomes a folder name/);
  expect(field.hint).not.toMatch(/Use Library path/);
});

test("an unreadable library-paths read is the same situation", () => {
  const field = renderField({ paths: [], loading: false, failed: true });

  expect(field.hasPicker).toBe(false);
  expect(field.hint).not.toMatch(/Use Library path/);
});

test("with the picker on screen the hint does point at it", () => {
  const field = renderField({ paths: ["D:/library"], loading: false, failed: false });

  expect(field.hasPicker).toBe(true);
  expect(field.hint).toMatch(/Use Library path/);
});

test("a template that is not a path shape earns no hint either way", () => {
  const field = renderField({ paths: [], loading: false, failed: false }, "$studio/$year");

  expect(field.hint).toBeNull();
});
