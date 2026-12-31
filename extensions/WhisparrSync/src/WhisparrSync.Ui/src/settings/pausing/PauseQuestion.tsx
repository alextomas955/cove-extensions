import { PortaledConfirm } from "../../common/ui/PortaledConfirm";
import type { PauseAsk } from "./pause";
import {
  PAUSE_CONFIRMATION,
  PAUSE_DOWNLOADS,
  RESUME_CONFIRMATION,
  RESUME_DOWNLOADS,
} from "./pauseCopy";

const QUESTION: Record<PauseAsk, { readonly label: string; readonly message: string }> = {
  pause: { label: PAUSE_DOWNLOADS, message: PAUSE_CONFIRMATION },
  resume: { label: RESUME_DOWNLOADS, message: RESUME_CONFIRMATION },
};

export function PauseQuestion({
  ask,
  onConfirm,
  onCancel,
}: Readonly<{ ask: PauseAsk; onConfirm: () => void; onCancel: () => void }>) {
  return (
    <PortaledConfirm
      {...QUESTION[ask]}
      destructive={false}
      onConfirm={onConfirm}
      onCancel={onCancel}
    />
  );
}
