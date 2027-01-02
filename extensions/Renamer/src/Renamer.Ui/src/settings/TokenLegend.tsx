import { Chip } from "../common/ui/chips";
import { templateUsesToken } from "./templateTokens";
import { TOKENS, type TokenEntry } from "./tokens";

/** The tint does not reach everyone, so the description also says that a token is in use. */
function describe(t: TokenEntry, used: boolean): string {
  return `${t.label}. Inserts ${t.insert}.${used ? " In use." : ""}`;
}

export function TokenLegend({
  onInsert,
  templates,
}: Readonly<{
  onInsert: (token: string) => void;
  templates: readonly string[];
}>) {
  return (
    <div>
      <p className="mb-1 text-xs text-secondary">
        Text inside <span className="font-mono">{"{ }"}</span> is left out when the tokens in it are
        empty.
      </p>
      <div className="flex flex-wrap gap-1">
        {TOKENS.map((t) => {
          const used = templateUsesToken(t.token, templates);
          return (
            <Chip
              key={t.token}
              selected={used}
              mono
              title={describe(t, used)}
              onClick={() => onInsert(t.insert)}
            >
              {t.token}
              {t.kind === "optional" ? <span className="ml-1 text-secondary">{"{ }"}</span> : null}
            </Chip>
          );
        })}
      </div>
    </div>
  );
}
