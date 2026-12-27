/**
 * The live preview: a debounced POST to /preview-sample with the unsaved options. The engine renders
 * every name; the hook only fetches.
 *
 * Each options change aborts the request before it, and an answer to an aborted request is dropped.
 * A failed refresh keeps the last good preview and raises `previewError`.
 */
import { useEffect, useState } from "react";
import { type RenamerOptions } from "./options";
import type { PreviewSampleResult } from "../wire";
import { renamerPreviewSample } from "../wire";

const PREVIEW_DEBOUNCE_MS = 250;

export interface UseRenamePreview {
  preview: PreviewSampleResult[] | null;
  previewError: boolean;
}

export function useRenamePreview(
  options: RenamerOptions | null,
  loading: boolean,
): UseRenamePreview {
  const [preview, setPreview] = useState<PreviewSampleResult[] | null>(null);
  const [previewError, setPreviewError] = useState(false);

  useEffect(() => {
    if (loading || options === null) return;
    const controller = new AbortController();
    const handle = setTimeout(() => {
      renamerPreviewSample({ body: { options }, signal: controller.signal, throwOnError: true })
        .then(({ data }) => {
          if (controller.signal.aborted) return;
          setPreview(data);
          setPreviewError(false);
        })
        .catch(() => {
          if (!controller.signal.aborted) setPreviewError(true);
        });
    }, PREVIEW_DEBOUNCE_MS);
    return () => {
      clearTimeout(handle);
      controller.abort();
    };
  }, [options, loading]);

  return { preview, previewError };
}
