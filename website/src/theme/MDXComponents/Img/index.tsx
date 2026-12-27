import { useEffect, useRef, useState, type ReactNode } from "react";
import OriginalImg from "@theme-original/MDXComponents/Img";
import type { Props } from "@theme/MDXComponents/Img";
import styles from "./styles.module.css";

/**
 * Draws a picture of a docs page. Pictures are captured at two file pixels per screen pixel, so the
 * size here is half the file's, and a small card is never drawn larger than it is in Cove. A WebP is
 * an animation, and gets a button that stops and plays it. Each picture links to its own file, so the
 * browser can show it larger.
 */
export default function Img({ width, height, ...props }: Props): ReactNode {
  const picture = { ...props, width: half(width), height: half(height) };
  if (props.src?.endsWith(".webp")) return <Animation {...picture} />;
  return (
    <FileLink {...picture}>
      <OriginalImg {...picture} />
    </FileLink>
  );
}

const half = (pixels: Props["width"]) => (pixels === undefined ? undefined : Number(pixels) / 2);

function FileLink({ src, alt, children }: Props): ReactNode {
  return (
    <a href={src} className={styles.link} aria-label={`${alt} Opens the picture at full size.`}>
      {children}
    </a>
  );
}

function Animation(props: Props): ReactNode {
  // Null until the browser has said whether the reader asked for less motion.
  const [playing, setPlaying] = useState<boolean | null>(null);

  useEffect(() => {
    setPlaying(!matchMedia("(prefers-reduced-motion: reduce)").matches);
  }, []);

  return (
    <>
      <FileLink {...props}>
        {playing === false ? (
          <FirstFrame {...props} />
        ) : (
          <OriginalImg {...props} className={playing === null ? styles.unchecked : undefined} />
        )}
      </FileLink>
      <button
        type="button"
        className={`button button--secondary button--sm ${styles.toggle}`}
        onClick={() => setPlaying(playing === false)}
      >
        {playing === false ? "Play animation" : "Stop animation"}
      </button>
    </>
  );
}

// A canvas draws only the first frame of an animated image.
function FirstFrame({ src, alt, width }: Props): ReactNode {
  const canvas = useRef<HTMLCanvasElement>(null);

  useEffect(() => {
    const image = new Image();
    image.onload = () => {
      if (!canvas.current) return;
      canvas.current.width = image.naturalWidth;
      canvas.current.height = image.naturalHeight;
      canvas.current.getContext("2d")?.drawImage(image, 0, 0);
    };
    image.src = src ?? "";
  }, [src]);

  return <canvas ref={canvas} role="img" aria-label={alt} style={{ width }} />;
}
