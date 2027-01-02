/** These never block a save. */
import { AlertTriangle } from "lucide-react";

import { HueText } from "@cove-extensions/ui-shared";

import { bracesBalanced, unknownTokens, suggestFor, isKnownToken } from "./templateTokens";

export function TemplateAdvisories({ value }: Readonly<{ value: string }>) {
  const lines: string[] = [];
  if (!bracesBalanced(value)) {
    lines.push("Unmatched { or }. The name still works, but check the braces.");
  }
  for (const tok of unknownTokens(value)) {
    const suggestion = suggestFor(tok);
    lines.push(
      suggestion
        ? `${tok} isn't a known token. It'll render as empty. Did you mean ${suggestion}?`
        : `${tok} isn't a known token. It'll render as empty.`,
    );
  }
  return <AdvisoryLines lines={lines} />;
}

/** For the fields that store a token name without its `$`. */
export function TokenAdvisory({ values }: Readonly<{ values: string[] }>) {
  const lines: string[] = [];
  for (const value of values) {
    if (isKnownToken(value)) continue;
    const suggestion = suggestFor(value); // returns a `$`-prefixed name or undefined
    const bare = suggestion ? suggestion.slice(1) : undefined;
    lines.push(
      bare
        ? `"${value}" isn't a known token. It'll be ignored. Did you mean ${bare}?`
        : `"${value}" isn't a known token. It'll be ignored.`,
    );
  }
  return <AdvisoryLines lines={lines} />;
}

function AdvisoryLines({ lines }: Readonly<{ lines: string[] }>) {
  if (lines.length === 0) return null;
  return (
    <div className="mt-1 space-y-1" role="status" aria-live="polite">
      {lines.map((line) => (
        <p key={line} className="text-xs">
          <HueText hue="amber">
            <span className="flex items-start gap-1">
              <AlertTriangle className="h-3 w-3 shrink-0" />
              <span>{line}</span>
            </span>
          </HueText>
        </p>
      ))}
    </div>
  );
}
