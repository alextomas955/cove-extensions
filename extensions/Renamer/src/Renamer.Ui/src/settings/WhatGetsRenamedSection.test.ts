// @vitest-environment jsdom
import { test, expect, afterEach } from "vitest";
import { createElement } from "react";
import { render, screen, cleanup } from "@testing-library/react";

import { WhatGetsRenamedSection } from "./WhatGetsRenamedSection";
import { someOptions } from "./testOptions";

const HEADING = "Required fields";
const HELPER = "An item missing any of these is skipped.";

afterEach(cleanup);

function renderSection() {
  render(createElement(WhatGetsRenamedSection, { options: someOptions(), set: () => undefined }));
}

test("the explanation is grouped under its heading, above the control", () => {
  renderSection();

  const helper = screen.getByText(HELPER);
  const control = screen.getByRole("combobox", { name: HEADING });

  const helperPrecedesControl = Boolean(
    helper.compareDocumentPosition(control) & Node.DOCUMENT_POSITION_FOLLOWING,
  );
  expect(helperPrecedesControl).toBe(true);
});

test("the control is named by its heading and nothing else", () => {
  renderSection();

  screen.getByText(HEADING);
  screen.getByRole("combobox", { name: HEADING });
});

test("the block is a group with its heading as the name and its explanation as the description", () => {
  renderSection();

  screen.getByRole("group", { name: HEADING, description: HELPER });
});
