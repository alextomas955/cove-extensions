import { Chip } from "../common/ui/chips";
import { templateUsesToken } from "./templateLogic";
import { TOKENS, type TokenEntry } from "./tokens";

function optionalTooltip(t: TokenEntry): string {
  return `Inserts ${t.insert}, an optional group that disappears when empty.`;
}

/** The tint does not reach everyone, so the description also says that a token is in use. */
function describe(t: TokenEntry, used: boolean): string {
  const base = t.kind === "optional" ? optionalTooltip(t) : t.label;
  return used ? `${base} Already in your template.` : base;
}

export function TokenLegend({
  onInsert,
  filenameTemplate,
  folderTemplate,
}: Readonly<{
  onInsert: (token: string) => void;
  filenameTemplate: string;
  folderTemplate: string;
}>) {
  return (
    <div>
      <p className="mb-1 text-xs text-muted">
        <span className="font-mono">{"{ }"}</span> tokens drop out with their punctuation when
        empty.
      </p>
      <div className="flex flex-wrap gap-1">
        {TOKENS.map((t) => {
          const used = templateUsesToken(t.token, filenameTemplate, folderTemplate);
          return (
            <Chip
              key={t.token}
              selected={used}
              mono
              title={describe(t, used)}
              onClick={() => {
                onInsert(t.insert);
              }}
            >
              {t.token}
              {t.kind === "optional" ? <span className="ml-1 text-muted">{"{ }"}</span> : null}
            </Chip>
          );
        })}
      </div>
    </div>
  );
}
