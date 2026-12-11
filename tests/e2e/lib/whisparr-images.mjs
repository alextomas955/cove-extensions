// The one site the Whisparr fixture image is declared. The fixture module, the smoke and any probe
// all resolve their reference through here, so a version bump is one deliberate edit rather than a
// search - and a bump is what obliges a re-run of the measurements taken against this build.
//
// Whisparr v5 publishes no release channel, so the pin is a develop build named by its digest. A
// tag is refused: a develop tag moves under a reader, and a digest is the only reference that names
// one build for good.

/**
 * The Whisparr image every fixture starts. The connection spec asserts the version it reports.
 *
 * The registry host is part of it: a reference missing one resolves to Docker Hub, which is a real
 * registry nobody named.
 */
export const WHISPARR_IMAGE =
  "ghcr.io/whisparr/whisparr@sha256:6b9a600793c40fcf946b9e39063567edd45636592ef01025919def1a78ea68be";

/**
 * The user the image runs the app as.
 *
 * `exec` runs as ROOT unless told otherwise, so anything a fixture creates inside the container
 * belongs to root by default - and the app then cannot write it, which it reports as a refusal
 * naming a user rather than a permission.
 */
export const APP_USER = "1000:1000";
