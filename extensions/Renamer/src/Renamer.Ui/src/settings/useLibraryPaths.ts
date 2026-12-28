import { useQuery } from "@tanstack/react-query";

import { renamerGetLibraryPathsOptions } from "../wire";
import type { LibraryPathsState } from "./options";

export function useLibraryPaths(): LibraryPathsState {
  const query = useQuery(renamerGetLibraryPathsOptions());

  return {
    paths: query.data?.paths ?? [],
    loading: query.isPending,
    failed: query.isError,
  };
}
