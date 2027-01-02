// @vitest-environment jsdom
import { test, expect, afterEach } from "vitest";
import { createElement } from "react";
import { render, cleanup } from "@testing-library/react";

import { LivePreviewPane } from "./LivePreviewPane";
import type { PreviewSampleResult } from "../wire";

const SAMPLE: PreviewSampleResult[] = [
  {
    sampleLabel: "Standard",
    oldName: "raw.mkv",
    newName: "Sorted Name.mkv",
    folder: "",
    flags: [],
    droppedFields: [],
  },
];

afterEach(cleanup);

function renderPane(preview: PreviewSampleResult[] | null, previewError: boolean) {
  const text = render(createElement(LivePreviewPane, { preview, previewError })).container
    .textContent;
  return {
    text,
    waiting: /rendering preview/i.test(text),
    showsRows: text.includes("Sorted Name.mkv"),
  };
}

test("a failed first preview says so and does not leave a spinner running under the error", () => {
  const pane = renderPane(null, true);

  expect(pane.waiting).toBe(false);
  expect(pane.text).toContain("Couldn't load the preview.");
});

test("a preview still on its way keeps the spinner", () => {
  const pane = renderPane(null, false);

  expect(pane.waiting).toBe(true);
});

test("a failed refresh over a good preview keeps the rows and drops the spinner", () => {
  const pane = renderPane(SAMPLE, true);

  expect(pane.showsRows).toBe(true);
  expect(pane.waiting).toBe(false);
  expect(pane.text).toContain("Couldn't refresh the preview, so it may be out of date.");
});

test("a healthy preview shows its rows and nothing else", () => {
  const pane = renderPane(SAMPLE, false);

  expect(pane.showsRows).toBe(true);
  expect(pane.waiting).toBe(false);
  expect(pane.text).not.toMatch(/Couldn't (load|refresh) the preview/);
});

test("a sample shows what the server had to change about its name", () => {
  const [sample] = SAMPLE;
  const pane = renderPane(
    [{ ...sample, flags: ["lengthReduced", "gatingSkip"], droppedFields: ["studio", "date"] }],
    false,
  );

  expect(pane.text).toContain("Dropped: studio, date.");
  expect(pane.text).toContain("Skipped: a required field is empty.");
});

test("the new folder stands with the new name, and not with the old one", () => {
  const [sample] = SAMPLE;
  const pane = renderPane([{ ...sample, folder: "Studio/2021" }], false);

  expect(pane.text).toContain("raw.mkvStudio / 2021 /Sorted Name.mkv");
});
