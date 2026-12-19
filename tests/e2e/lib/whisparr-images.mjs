/**
 * The Whisparr image every fixture starts. The settings-slice spec asserts the version it reports.
 *
 * Whisparr v5 publishes no release channel, so this is a develop build named by its digest: a develop
 * tag moves. The registry host is part of the reference because one without it resolves to Docker
 * Hub.
 */
export const WHISPARR_IMAGE =
  "ghcr.io/whisparr/whisparr@sha256:6b9a600793c40fcf946b9e39063567edd45636592ef01025919def1a78ea68be";

/**
 * The user the image runs the app as.
 *
 * `exec` runs as root unless told otherwise, so what a fixture creates inside the container belongs
 * to root, and the app cannot write it.
 */
export const APP_USER = "1000:1000";
