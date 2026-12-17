/**
 * The declared library roots that contain `path`, as the roots' own strings.
 *
 * Every match is returned, because roots can be nested and which of them owns a path is the caller's
 * question. Containment is judged on whole segments, so a root does not contain a sibling directory
 * whose name starts with its own.
 *
 * @param {string} path
 * @param {string[]} roots
 * @returns {string[]}
 */
export function libraryRootsContaining(path, roots) {
  return roots.filter((root) => {
    // Trimmed by slicing rather than by `/\/+$/`, whose backtracking is quadratic in a run of
    // trailing slashes.
    let trimmed = root;
    while (trimmed.endsWith("/")) {
      trimmed = trimmed.slice(0, -1);
    }
    return path === trimmed || path.startsWith(`${trimmed}/`);
  });
}
