/**
 * The Whisparr image every fixture starts. The connect spec asserts the version it reports.
 *
 * Whisparr v5 publishes no release channel, so this is a develop build. It is named by its digest,
 * because a develop tag moves.
 */
export const WHISPARR_IMAGE =
  "ghcr.io/whisparr/whisparr@sha256:8bc2205a567a3eee23f4f012042b71fa1d93674be315b422de924140b07c683b";

/**
 * The user the image runs the app as. `exec` runs as root by default, and the app cannot write what
 * root creates.
 *
 * An import into a directory this user cannot write reports success and attaches nothing.
 */
export const WHISPARR_APP_USER = "1000:1000";
