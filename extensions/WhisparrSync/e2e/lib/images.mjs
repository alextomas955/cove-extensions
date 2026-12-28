// The images this suite starts beside Cove. CI pulls them before the suite runs.
import { STUB_IMAGE } from "@cove-extensions/e2e/stub-container";

import { QBITTORRENT_IMAGE } from "./qbittorrent-container.mjs";
import { WHISPARR_IMAGE } from "./whisparr-images.mjs";

export default [WHISPARR_IMAGE, QBITTORRENT_IMAGE, STUB_IMAGE];
