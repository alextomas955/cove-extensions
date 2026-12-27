// A module of its own because fixtures.mjs imports harness.mjs, and both need the client.

/**
 * A `{get,post,put,delete}` JSON client over one Cove instance.
 *
 * It never throws on an HTTP status. Only a transport failure or an abort through `signal` rejects.
 *
 * `baseUrl` and `token` accept a value or a getter. A restart replaces the token and can change the
 * port, so a client that outlives one takes `() => harness.baseUrl` and `() => harness.token`.
 *
 * Every body is JSON-encoded, also one that is already a JSON string. The extension data store expects
 * that second encoding.
 *
 * `headers` go on every request and win over the client's own.
 *
 * The answer carries `contentType` because a status alone does not show that a route exists: an app
 * with a single-page frontend answers an unknown path with its index and a 200.
 *
 * @param {string|(() => string)} baseUrl
 * @param {string|undefined|(() => string|undefined)} [token]
 * @param {{headers?: Record<string,string>|(() => Record<string,string>)}} [options]
 */
export function createApiClient(baseUrl, token, { headers } = {}) {
  const resolveBase = () => (typeof baseUrl === "function" ? baseUrl() : baseUrl);
  const resolveToken = () => (typeof token === "function" ? token() : token);
  const resolveHeaders = () => (typeof headers === "function" ? headers() : headers) ?? {};

  /** @param {{signal?: AbortSignal}} [options] - `signal` bounds this single call. */
  async function call(method, path, body, { signal } = {}) {
    const hasBody = body !== undefined;
    const bearer = resolveToken();
    const res = await fetch(`${resolveBase()}${path}`, {
      method,
      headers: {
        ...(hasBody ? { "Content-Type": "application/json" } : {}),
        ...(bearer ? { Authorization: `Bearer ${bearer}` } : {}),
        ...resolveHeaders(),
      },
      body: hasBody ? JSON.stringify(body) : undefined,
      signal,
    });
    const text = await res.text();
    let json;
    try {
      json = text ? JSON.parse(text) : undefined;
    } catch {
      json = undefined;
    }
    return {
      status: res.status,
      ok: res.ok,
      json,
      text,
      contentType: res.headers.get("content-type") ?? "",
    };
  }

  return {
    /** Re-resolved on every read, so it follows a port a restart republished. */
    get baseUrl() {
      return resolveBase();
    },
    get: (path, options) => call("GET", path, undefined, options),
    post: (path, body, options) => call("POST", path, body, options),
    put: (path, body, options) => call("PUT", path, body, options),
    delete: (path, options) => call("DELETE", path, undefined, options),
  };
}
