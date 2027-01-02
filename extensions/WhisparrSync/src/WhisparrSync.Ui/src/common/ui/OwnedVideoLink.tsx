import type { MissingOwnedCopy } from "../../wire";
import { InAppLink } from "./PlaceSentence";

/** The title of a video of the library, inside the sentence of `mayHaveScene`. */
export function OwnedVideoLink({ video }: Readonly<{ video: MissingOwnedCopy }>) {
  return (
    <InAppLink
      href={`/video/${String(video.videoId)}`}
      className="font-medium text-foreground underline decoration-accent/40 underline-offset-4 hover:text-accent"
    >
      {video.title}
    </InAppLink>
  );
}
