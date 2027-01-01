/**
 * These mirror the C# Tokenizer: a token is `$` and then letters, digits or `_`; `$$` is a literal
 * `$`, and a name after it is still a token; braces nest; and case does not count.
 */
import { kindSettings } from "./kindSettings";
import { RENAMABLE_KINDS, type RenamerOptions } from "./options";
import { TOKENS } from "./tokens";

const KNOWN = new Set(TOKENS.map((t) => t.token.slice(1).toLowerCase()));

/** Without the `$`, as the settings store them. */
export const BARE_TOKENS: readonly string[] = TOKENS.map((t) => t.token.slice(1));

export function isKnownToken(name: string): boolean {
  const bare = name.startsWith("$") ? name.slice(1) : name;
  return KNOWN.has(bare.toLowerCase());
}

export function bracesBalanced(s: string): boolean {
  let depth = 0;
  for (const c of s) {
    if (c === "{") depth++;
    else if (c === "}") {
      depth--;
      if (depth < 0) return false;
    }
  }
  return depth === 0;
}

const NAME_CHAR = /[\p{L}\p{N}_]/u;

function tokenNames(s: string): string[] {
  const names: string[] = [];
  let i = 0;
  while (i < s.length) {
    if (s[i] !== "$") {
      i++;
    } else if (s[i + 1] === "$") {
      // The pair is one literal `$`. When a name follows, the second `$` starts a token.
      i += NAME_CHAR.test(s[i + 2] ?? "") ? 1 : 2;
    } else {
      let j = i + 1;
      while (j < s.length && NAME_CHAR.test(s[j])) j++;
      if (j > i + 1) names.push(s.slice(i + 1, j));
      i = Math.max(j, i + 1);
    }
  }
  return names;
}

export function unknownTokens(s: string): string[] {
  const seen = new Set<string>();
  const unknown: string[] = [];
  for (const name of tokenNames(s)) {
    const lower = name.toLowerCase();
    if (!KNOWN.has(lower) && !seen.has(lower)) {
      seen.add(lower);
      unknown.push(`$${name}`);
    }
  }
  return unknown;
}

/**
 * The filename template and every folder template that a rename can use. A rule group counts as
 * switched on until it is set to false, as it does on the server.
 */
export function templatesOf(options: RenamerOptions): string[] {
  const kinds = RENAMABLE_KINDS.map((kind) => kindSettings(options.kinds, kind));
  const destinations = [
    ...kinds.filter((kind) => kind.enabled).map((kind) => kind.destination),
    options.unorganizedDestination,
    ...(options.routeByTag === false ? [] : Object.values(options.tagDestinations)),
    ...(options.routeByStudio === false ? [] : Object.values(options.studioDestinations)),
    ...(options.routeByPath === false ? [] : options.pathDestinations.map((rule) => rule.dest)),
  ];
  return [
    options.filenameTemplate,
    options.folderTemplate,
    ...destinations.flatMap((destination) => destination?.template ?? []),
  ];
}

export function templateUsesToken(token: string, templates: readonly string[]): boolean {
  const want = (token.startsWith("$") ? token.slice(1) : token).toLowerCase();
  return templates.some((t) => tokenNames(t).some((name) => name.toLowerCase() === want));
}

function editDistance(a: string, b: string): number {
  const m = a.length;
  const n = b.length;
  const row = Array.from({ length: n + 1 }, (_, j) => j);
  for (let i = 1; i <= m; i++) {
    let prev = row[0];
    row[0] = i;
    for (let j = 1; j <= n; j++) {
      const tmp = row[j];
      row[j] = a[i - 1] === b[j - 1] ? prev : Math.min(prev, row[j - 1], row[j]) + 1;
      prev = tmp;
    }
  }
  return row[n];
}

export function suggestFor(token: string): string | undefined {
  const name = (token.startsWith("$") ? token.slice(1) : token).toLowerCase();
  let best: string | undefined;
  let bestDist = Infinity;
  for (const known of KNOWN) {
    const d = editDistance(name, known);
    if (d < bestDist) {
      bestDist = d;
      best = known;
    }
  }
  return best !== undefined && bestDist > 0 && bestDist <= 2 ? `$${best}` : undefined;
}
