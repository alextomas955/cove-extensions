// WebUI sign-in is bypassed in a config written before the first start, because an unconfigured
// qBittorrent makes a random password and rewrites the file on exit.
import { GenericContainer, Wait } from "testcontainers";

export const QBITTORRENT_IMAGE = "ghcr.io/linuxserver/qbittorrent:5.3.1";
const PORT = 8080;
const HOST = "qbittorrent";

/** The category Whisparr gives a grab. */
const CATEGORY = "whisparr";

// Peer discovery is off. Tests that run at the same time download the same file, and one client would
// finish from another a torrent whose indexer serves nothing.
//
// CSRF and host-header validation are off because Whisparr reaches the WebUI by a container alias and
// the test process by a mapped host port, and neither matches the same-origin default.
function configFileContent(downloadDir) {
  return [
    "[BitTorrent]",
    String.raw`Session\DefaultSavePath=${downloadDir}`,
    String.raw`Session\TempPathEnabled=false`,
    String.raw`Session\DHTEnabled=false`,
    String.raw`Session\LSDEnabled=false`,
    String.raw`Session\PeXEnabled=false`,
    "",
    "[Preferences]",
    String.raw`WebUI\Address=*`,
    String.raw`WebUI\Port=${PORT}`,
    String.raw`WebUI\LocalHostAuth=false`,
    String.raw`WebUI\AuthSubnetWhitelistEnabled=true`,
    String.raw`WebUI\AuthSubnetWhitelist=0.0.0.0/0`,
    String.raw`WebUI\CSRFProtection=false`,
    String.raw`WebUI\HostHeaderValidation=false`,
    String.raw`Downloads\SavePath=${downloadDir}`,
    "",
  ].join("\n");
}

/**
 * Mount the volume Whisparr imports into, at the path Whisparr uses. Whisparr looks for the
 * finished file at the path qBittorrent reports and imports it by hardlink, which cannot cross a
 * device.
 *
 * @param {{ networkName: string, dataVolume: string, dataMount: string, downloadDir: string }} options
 */
export async function startQBittorrent({ networkName, dataVolume, dataMount, downloadDir }) {
  const container = await new GenericContainer(QBITTORRENT_IMAGE)
    .withExposedPorts(PORT)
    .withNetworkMode(networkName)
    .withNetworkAliases(HOST)
    .withEnvironment({
      PUID: "1000",
      PGID: "1000",
      TZ: "Etc/UTC",
      WEBUI_PORT: String(PORT),
    })
    .withBindMounts([{ source: dataVolume, target: dataMount, mode: "rw" }])
    .withCopyContentToContainer([
      {
        content: configFileContent(downloadDir),
        target: "/config/qBittorrent/qBittorrent.conf",
      },
    ])
    .withWaitStrategy(Wait.forHttp("/api/v2/app/version", PORT).forStatusCode(200))
    .withStartupTimeout(180_000)
    .start();

  const urlFromHost = `http://${container.getHost()}:${container.getMappedPort(PORT)}`;

  // A grab names this category, so it is created first.
  const created = await fetch(`${urlFromHost}/api/v2/torrents/createCategory`, {
    method: "POST",
    headers: { "content-type": "application/x-www-form-urlencoded" },
    body: new URLSearchParams({ category: CATEGORY, savePath: downloadDir }),
  });
  if (!created.ok) {
    throw new Error(
      `startQBittorrent: creating the "${CATEGORY}" category answered ${created.status}.`,
    );
  }

  return {
    host: HOST,
    port: PORT,
    category: CATEGORY,

    async torrents() {
      return await (await fetch(`${urlFromHost}/api/v2/torrents/info`)).json();
    },

    stop: () => container.stop(),
  };
}
