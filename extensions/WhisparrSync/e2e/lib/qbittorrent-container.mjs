// A real torrent engine, so a grab flows all the way: indexer, grab, download, import, Cove.
//
// WebUI auth is bypassed in a config written before the first start. The first run of an unconfigured
// qBittorrent mints a random password into its log, and it rewrites the file on exit.
import { GenericContainer, Wait } from "testcontainers";

/**
 * The CI workflow imports this to pull the image before the suite runs.
 *
 * @public
 */
export const QBITTORRENT_IMAGE = process.env.QBIT_IMAGE ?? "ghcr.io/linuxserver/qbittorrent:5.3.1";
const PORT = 8080;
const HOST = "qbittorrent";

/** The category a grab is assigned, which is what routes the completed file into the shared path. */
const CATEGORY = "whisparr";

// CSRF and host-header validation are off because Whisparr reaches the WebUI by a container alias and
// the test process by a mapped host port, and neither matches the same-origin default.
function configFileContent(downloadDir) {
  return [
    "[BitTorrent]",
    "Session\\DefaultSavePath=" + downloadDir,
    "Session\\TempPathEnabled=false",
    "",
    "[Preferences]",
    "WebUI\\Address=*",
    "WebUI\\Port=" + PORT,
    "WebUI\\LocalHostAuth=false",
    "WebUI\\AuthSubnetWhitelistEnabled=true",
    "WebUI\\AuthSubnetWhitelist=0.0.0.0/0",
    "WebUI\\CSRFProtection=false",
    "WebUI\\HostHeaderValidation=false",
    "Downloads\\SavePath=" + downloadDir,
    "",
  ].join("\n");
}

/**
 * Starts qBittorrent on `networkName`, mounting `dataVolume` at `dataMount` and downloading into
 * `downloadDir`.
 *
 * Mount the volume Whisparr imports into, at the path Whisparr uses: Whisparr looks for the completed
 * file at the path qBittorrent reports and imports it by hardlink, which cannot cross a device.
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

  // The category has to exist before a grab is assigned to it, or the completed file lands in the
  // default path and Whisparr looks for it where the grab said it would be.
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
    /** Where another container on the network reaches the WebUI. */
    host: HOST,
    port: PORT,
    category: CATEGORY,

    /** Every torrent qBittorrent holds, as its own API reports them. */
    async torrents() {
      const answered = await fetch(`${urlFromHost}/api/v2/torrents/info`);
      if (!answered.ok) {
        throw new Error(`qBittorrent: the torrent list answered ${answered.status}`);
      }
      return answered.json();
    },

    stop: () => container.stop(),
  };
}
