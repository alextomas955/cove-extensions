import { Mark } from "../common/ui/MarkedLine";
import { noticeTextOf } from "../common/ui/Notice";
import { PlaceSentence } from "../common/ui/PlaceSentence";

const SIZE_CLASS = {
  xs: { text: "text-xs", mark: "mt-0.5 h-3.5 w-3.5 shrink-0" },
  sm: { text: "text-sm", mark: "mt-0.5 h-4 w-4 shrink-0" },
};

/** What went wrong in one row. The first sentence says it, and the rest says what to do. */
export function ProblemLine({
  sentence,
  size,
  whisparrBase,
  className,
}: Readonly<{
  sentence: string;
  size: keyof typeof SIZE_CLASS;
  whisparrBase: string;
  className: string;
}>) {
  const { title, body } = noticeTextOf(sentence);
  return (
    <p className={`flex items-start gap-2 text-secondary ${SIZE_CLASS[size].text} ${className}`}>
      <Mark mark="problem" className={SIZE_CLASS[size].mark} />
      <span className="min-w-0" style={{ overflowWrap: "anywhere" }}>
        <span className="font-medium text-foreground">{title}.</span>{" "}
        {body !== null && <PlaceSentence sentence={body} whisparrBase={whisparrBase} />}
      </span>
    </p>
  );
}
