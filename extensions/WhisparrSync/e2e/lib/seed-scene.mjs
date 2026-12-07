// Gives a scene the shared entity seeder wrote the facts a search for it needs.
//
// The datastore rather than the add route, for the reason the shared entity seeder gives: an add
// resolves its identifier against the vendor's metadata service, which is a third party no sealed
// run controls.
//
// A committed Python file is copied in and run, never a script assembled in the shell: a heredoc
// carries CRLF into every path it handles, and the failure then blames the path.
import { join } from "node:path";

const DATER_SOURCE = join(import.meta.dirname, "date-seeded-scene.py");
const DATER_TARGET = "/opt/harness/date-seeded-scene.py";

/** The app's own user, which a copied file has to be handed to before the app can run it. */
const APP_USER = "1000:1000";

/**
 * The date this suite's scenes are dated, and the site they belong to.
 *
 * One pair, because the indexer stub echoes whatever date the query carries and the instance matches
 * a release to a scene on the two together. Two specs disagreeing about either would each search for
 * something the other's stub does not answer.
 */
export const SCENE_RELEASE_DATE = "2025-01-01";
export const SCENE_SITE = "Tushy Raw";

/**
 * Gives a seeded scene the site and date its instance searches by.
 *
 * The shared entity seeder writes only the columns the schema declares NOT NULL, which leaves a scene
 * with neither. The instance builds its search query from those two and nothing else, so without
 * them the interactive search answers an empty list having asked no indexer anything.
 */
export async function dateSeededScene(container, foreignId) {
  await container.copyFilesToContainer([{ source: DATER_SOURCE, target: DATER_TARGET }]);
  await container.exec(["chown", APP_USER, DATER_TARGET], { user: "root" });

  // As the app's own user, so the write-ahead and shared-memory siblings it touches keep belonging to
  // the process that goes on using them.
  const written = await container.exec(
    [
      "python3",
      DATER_TARGET,
      "--foreign-id",
      foreignId,
      "--release-date",
      SCENE_RELEASE_DATE,
      "--studio-title",
      SCENE_SITE,
    ],
    { user: APP_USER },
  );
  if (written.exitCode !== 0) {
    throw new Error(`dateSeededScene: ${written.output.trim()}`);
  }

  // The columns it set and the columns the build declares. A caller prints this when an import went
  // unannounced: a column the build does not declare is skipped rather than written, and a skipped
  // column looks exactly like one that was written.
  return written.output.trim();
}
