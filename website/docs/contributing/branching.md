---
sidebar_position: 8
---

# Branching

- Branch from `main` and open the pull request against `main`. If your work depends on an unmerged
  branch, branch from that one.
- `main` is squash-merged. Rebase onto `origin/main` and force-push your branch. Never merge `main`
  back in, or the pull request shows files you did not touch.
- CI builds and tests every extension on every pull request, whatever files changed.
- CI also runs once a day against the newest Cove releases. A failure that appears only there is not
  from your branch.
- A release starts from a tag. See [Releasing](./releasing).
