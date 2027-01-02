import type { ReactNode } from "react";

/** A long name, path or address breaks after a separator where it can, and not inside a word. */
export function Breakable({ text }: Readonly<{ text: string }>) {
  const parts: ReactNode[] = [];
  let at = 0;
  for (const part of text.split(/(?<=[._:/\\-])(?![._:/\\-])/)) {
    if (at > 0) parts.push(<wbr key={at} />);
    parts.push(part);
    at += part.length;
  }
  return <>{parts}</>;
}
