// Stands in for the QueryClient Cove mounts above every extension surface. Retries are off, because
// Cove's client retries a failed query once and a test that scripts one failure would wait for the
// second. The freshness window is Cove's, copied from its createAppQueryClient, so a surface that
// serves a cached answer in Cove does so here.
import { createElement, type ReactElement, type ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";

export function createTestQueryClient(): QueryClient {
  return new QueryClient({
    defaultOptions: { queries: { retry: false, retryDelay: 0, staleTime: 30_000 } },
  });
}

// A test that renders again has to pass the same `client`, or each render gets its own cache.
export function withQueryClient(
  children: ReactNode,
  client: QueryClient = createTestQueryClient(),
): ReactElement {
  return createElement(QueryClientProvider, { client }, children);
}
