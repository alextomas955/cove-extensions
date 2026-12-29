# Shared end-to-end harness

This harness starts a real, empty Cove from the official container image, installs an extension's package
into it, and lets a Playwright test drive it over HTTP and in a browser. Nothing is mounted from the host
and nothing on your machine is changed.

This file is for people who change the harness itself. For the rest, read:

- [Testing](https://alextomas955.github.io/cove-extensions/contributing/testing#run-the-end-to-end-suite):
  run a suite, read a failure, and what CI runs.
- [Add an end-to-end suite](https://alextomas955.github.io/cove-extensions/contributing/authoring-e2e):
  write a suite, and the fixtures a test gets.

Each file under `lib/` says what it does. This file has the facts that span more than one of them.

## The parts

- **The stack.** [`docker/docker-compose.yml`](docker/docker-compose.yml) starts Cove and a Postgres whose
  data is lost with the container. Docker assigns the host port.
  `startHarness()` in [`lib/harness.mjs`](lib/harness.mjs) drives the stack through
  [Testcontainers](https://node.testcontainers.org/).
- **The package.** [`lib/stage-extension.mjs`](lib/stage-extension.mjs) runs the packer that a release
  runs. It refuses an assembly or a UI bundle older than the sources it is built from, the shared
  packages included.
  [`lib/install-extension.mjs`](lib/install-extension.mjs) uploads the ZIP through Cove's own install
  route.
- **Media.** Cove cannot create a library item without a file.
  [`lib/seed-media.mjs`](lib/seed-media.mjs) copies a small real file into the container and registers it
  through Cove's API.
- **Waiting.** A read can lag behind the write that answered `200`. Poll it with `pollUntil()` from
  [`lib/poll.mjs`](lib/poll.mjs). Do not add a fixed sleep.
- **The first-run wizard.** Cove shows its setup wizard until an owner account exists. The `harness`
  fixture creates the owner, and the `page` fixture sets the `cove-setup-dismissed` flag that closes the
  wizard's other check.

## Workers

- One Cove runs per Playwright worker, not per test. A worker runs its tests one at a time.
- The worker count is a fixed number in [`playwright.config.mjs`](playwright.config.mjs), because the CPU
  and memory of the machine are the limit. The peak is two stacks per worker: a test with an isolated
  instance starts a second one. Override the count with `--workers=N`.
- Playwright shares a worker only between files whose worker fixtures agree. So two extensions never
  share one Cove.

## Networks

[`lib/global-setup.mjs`](lib/global-setup.mjs) creates one Docker network per worker slot, named
`cove-e2e-<checkout hash>-<slot>`, before any browser starts. Every stack of that worker joins it.
`COVE_E2E_NETWORK` overrides the name before the slot.

Docker can hold only a small number of networks. Testcontainers' reaper removes those of a run some seconds
after the run ends, also when it was killed. Runs at the same time share one reaper, so it removes them after
the last run.

Two stacks can share a network, so each has its own names there: `db-<stack token>` and
`cove-<stack token>`.

### A blank page with `net::ERR_NETWORK_CHANGED`

Chromium stops every request in flight when the host gets a new IP address. Those requests include the
app's own scripts, so the page stays blank on the correct URL, with no script error. No Chromium flag
turns this off ([chromium 974711](https://bugs.chromium.org/p/chromium/issues/detail?id=974711),
[docker/for-linux#914](https://github.com/docker/for-linux/issues/914)).

A run has two sources of new addresses:

- **A new Docker network.** That is why the networks exist before the first browser.
- **A new container.** The kernel configures IPv6 on its network interface. CI sets
  `net.ipv6.conf.default.disable_ipv6=1`. If you see this on your own Linux host, set it there too.

Docker Desktop on macOS has neither, because its networks are inside a virtual machine.

## Other containers

[`lib/stub-container.mjs`](lib/stub-container.mjs) starts a stand-in for an outside service on the
network of a running Cove. Stop such a container before `harness.stop()`.

What only one extension needs is in that extension's `e2e/lib/`. The Whisparr container is in
[`extensions/WhisparrSync/e2e/lib/`](../../extensions/WhisparrSync/e2e/lib).

## An instance with authentication on

The worker's Cove runs with authentication off. Every request then has every permission, so a permission
test there proves nothing. The setting covers the whole instance, so such a spec needs its own:

- `test.use({ coveEnv: { COVE_E2E_AUTH_ENABLED: "true" } })` at the top of the file gives it one.
- `createRestrictedUser()` makes a user that Cove's row filters apply to. They do not apply to the owner.
  Pass that user's token to `createApiClient`.
- Assert first that the restricted user does not hold the wildcard permission. Without that check, the
  spec also passes when authentication was never on.

Renamer's `authorization-filters.spec.mjs` is the example.

## Remove leftover containers

A run that is killed, or a worker that crashes during startup, can leave containers. These commands also
stop any other run on the same Docker:

```sh
docker ps -a --filter "label=org.testcontainers=true" -q | xargs -r docker rm -f
docker ps -a --filter "name=testcontainers" -q | xargs -r docker rm -f
docker network ls --filter "label=com.cove-extensions.e2e" -q | xargs -r docker network rm
```

The first removes the Whisparr, stub and download client containers, and the reaper. The second removes the
Cove stacks. The third removes the networks, also those of a deleted worktree.

## Limits

- The ZIP upload is the only install path the harness tests. It does not install from Cove's registry.
- The harness needs Linux containers, because Cove has no Windows image. Docker Desktop runs them on
  Windows and macOS. GitHub's Windows and macOS runners cannot.
