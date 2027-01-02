import { useId, type CSSProperties, type ReactNode } from "react";

/** An icon with no frame, which is as small as the icon itself from `sm` up. */
export function IconButton({
  label,
  labelEndId,
  onClick,
  style,
  children,
}: Readonly<{
  label: string;
  /** The id of an element whose text ends the label. */
  labelEndId?: string;
  onClick: () => void;
  style?: CSSProperties;
  children: ReactNode;
}>) {
  const id = useId();
  return (
    <button
      id={id}
      type="button"
      aria-label={label}
      aria-labelledby={labelEndId === undefined ? undefined : `${id} ${labelEndId}`}
      onClick={onClick}
      style={style}
      className="flex h-11 w-11 shrink-0 items-center justify-center text-muted hover:text-foreground sm:h-auto sm:w-auto"
    >
      {children}
    </button>
  );
}
