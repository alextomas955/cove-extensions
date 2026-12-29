#!/usr/bin/env node
// Checks that Cove has a style for each class an extension's UI uses. An extension ships no stylesheet, and
// Cove's Tailwind build emits only the classes that Cove's own source uses.
//
// The source is read from the git tag of the highest version the extensions declare, so a newer checkout gives
// the same answer. Tailwind comes from the checkout, so run "npm ci" in its ui/ folder first.

import { execFileSync } from "node:child_process";
import { mkdtempSync, readdirSync, readFileSync, rmSync } from "node:fs";
import { createRequire } from "node:module";
import { tmpdir } from "node:os";
import path from "node:path";
import process from "node:process";
import ts from "typescript";
import { highestDeclaredFloor, readExtensionFloors } from "./cove-versions.mjs";
import { readCatalog } from "./repo-files.mjs";

const repoRoot = path.resolve(import.meta.dirname, "..");

/**
 * The Tailwind classes in `source` that Cove has no style for. Any other class name is not reported, because it can
 * be a name that a test or Cove's own stylesheet looks for.
 *
 * In a class list a name counts when it has the form of a Tailwind class, so a wrong color name is found. A class list
 * is a `className`, or a string in which each word can be a class and Cove styles at least one. In another string a name counts only when Tailwind has a
 * style for it, because the string can hold anything. A single word such as "lowercase" counts only in a `className`,
 * because it is also English.
 *
 * @param {{ uses: (name: string) => boolean, hasForm: (name: string) => boolean, hasStyle: (name: string) => boolean }} tailwind
 *   `uses` says whether Cove's source has the name, `hasForm` whether it has the form of a Tailwind class, and `hasStyle`
 *   whether Tailwind or Cove's stylesheet has a style for it.
 */
export function findUnstyledClasses(source, { uses, hasForm, hasStyle }) {
  const file = ts.createSourceFile("source.tsx", source, ts.ScriptTarget.Latest, true);
  const found = [];

  const isStyled = (name) => uses(name) && hasStyle(name);

  function check(node, text, inClassName) {
    // The NUL marks where a template inserts a value, so a name with one is only a part of a name.
    const names = text.split(/\s+/).filter((name) => !name.includes("\0"));
    const isClassList =
      inClassName ||
      (names.some(isStyled) &&
        names.every((name) => name === "" || isStyled(name) || hasForm(name)));
    for (const name of names) {
      if (isStyled(name) || (!inClassName && /^[a-z]*$/.test(name))) continue;
      if (isClassList ? hasForm(name) : hasStyle(name)) {
        found.push({ name, line: file.getLineAndCharacterOfPosition(node.getStart()).line + 1 });
      }
    }
  }

  function visit(node, inClassName) {
    if (ts.isStringLiteralLike(node)) check(node, node.text, inClassName);
    if (ts.isTemplateExpression(node)) {
      const parts = [node.head, ...node.templateSpans.map((span) => span.literal)];
      check(node, parts.map((part) => part.text).join("\0"), inClassName);
    }
    const isClassName = ts.isJsxAttribute(node) && /className$/i.test(node.name.getText());
    ts.forEachChild(node, (child) => visit(child, inClassName || isClassName));
  }
  visit(file, false);
  return found;
}

/** Collects the classes as Cove's own build does: `@tailwindcss/vite` scans the whole ui/ folder. */
async function readCove(coveRepo, version) {
  const requireFromCove = createRequire(path.join(coveRepo, "ui/package.json"));
  const { Scanner } = requireFromCove("@tailwindcss/oxide");
  const { __unstable__loadDesignSystem } = requireFromCove("@tailwindcss/node");

  const folder = mkdtempSync(path.join(tmpdir(), "cove-host-classes-"));
  try {
    const archive = path.join(folder, "ui.tar");
    // Each developer has git and tar in another folder, so neither call can name a fixed one.
    execFileSync("git", ["-C", coveRepo, "archive", "-o", archive, version, "ui"]); // NOSONAR
    // A relative path, because GNU tar reads `C:` as the name of a remote host.
    execFileSync("tar", ["-xf", "ui.tar"], { cwd: folder }); // NOSONAR
    const ui = path.join(folder, "ui");

    const scanner = new Scanner({ sources: [{ base: ui, pattern: "**/*", negated: false }] });
    const used = new Set(scanner.scan());
    const css = readFileSync(path.join(ui, "src/index.css"), "utf8");
    const ownClasses = new Set(Array.from(css.matchAll(/\.([a-z][\w-]*)/g), ([, name]) => name));
    const design = await __unstable__loadDesignSystem(css, { base: path.join(coveRepo, "ui/src") });
    return {
      uses: (name) => used.has(name),
      hasForm: (name) => design.parseCandidate(name).length > 0,
      hasStyle: (name) => ownClasses.has(name) || design.candidatesToCss([name])[0] !== null,
    };
  } finally {
    rmSync(folder, { recursive: true, force: true });
  }
}

async function main() {
  const coveRepo = path.resolve(process.env.COVE_REPO ?? path.join(repoRoot, "../cove"));
  const version = `v${highestDeclaredFloor(readExtensionFloors()).floor}`;
  const cove = await readCove(coveRepo, version);

  const uiPaths = readCatalog(repoRoot).flatMap((entry) => entry.uiPath ?? []);
  const files = [...uiPaths, "shared/ui-shared"].flatMap((ui) =>
    readdirSync(path.join(repoRoot, ui, "src"), { recursive: true })
      .filter((name) => /(?<!\.test)\.tsx?$/.test(name))
      .map((name) => path.join(ui, "src", name)),
  );
  const missing = files.flatMap((file) =>
    findUnstyledClasses(readFileSync(path.join(repoRoot, file), "utf8"), cove).map(
      ({ name, line }) => `  ${file.replaceAll("\\", "/")}:${line}  ${name}`,
    ),
  );
  if (missing.length > 0) {
    console.error(
      `check-host-classes: Cove ${version} has no style for these classes. Use a class that Cove uses, or an inline style.\n${missing.join("\n")}`,
    );
    process.exitCode = 1;
    return;
  }
  console.log(`check-host-classes: OK (${files.length} files against Cove ${version})`);
}

if (import.meta.main) {
  try {
    await main();
  } catch (error) {
    console.error(`check-host-classes: ${error.message}`);
    process.exitCode = 1;
  }
}
