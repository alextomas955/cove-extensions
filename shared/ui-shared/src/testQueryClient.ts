// Stands in for the QueryClient that Cove mounts above every extension page, with the same
// freshness window. Retries are off, so one failed answer is enough. A query that sets its own
// `retry` retries at once.
import { createElement, type ReactElement, type ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";

export function createTestQueryClient(): QueryClient {
  return new QueryClient({
    defaultOptions: { queries: { retry: false, retryDelay: 0, staleTime: 30_000 } },
  });
}

// A test that renders again must pass the same `client`. The default is a new one each time, with
// an empty cache.
export function withQueryClient(
  children: ReactNode,
  client: QueryClient = createTestQueryClient(),
): ReactElement {
  return createElement(QueryClientProvider, { client }, children);
}
