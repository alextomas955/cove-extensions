import type { CSSProperties, ReactNode } from "react";

/** An icon with no frame, which is as small as the icon itself from `sm` up. */
export function IconButton({
  label,
  onClick,
  style,
  children,
}: Readonly<{
  label: string;
  onClick: () => void;
  style?: CSSProperties;
  children: ReactNode;
}>) {
  return (
    <button
      type="button"
      aria-label={label}
      onClick={onClick}
      style={style}
      className="flex h-11 w-11 shrink-0 items-center justify-center text-muted hover:text-foreground sm:h-auto sm:w-auto"
    >
      {children}
    </button>
  );
}
