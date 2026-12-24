# Maps are not committed here

This is the public repository of the W3Kit tool. The user's own maps live in the same working folder, but they must never be committed: no sources, scripts, data, docs, references or built `.w3x` files.

- Commit only the tool itself: `src`, `tests`, `tools`, `docs`, `spikes` and the demo maps in `maps/`.
- Every other top-level folder with a map stays local. This overrides the general "commit after each task" rule: finish map work without a commit.
- When starting a new map folder, add it to `.git/info/exclude`. Do not list it in `.gitignore`, which is public.
- Never use `git add -f` on map folders, and do not run `git clean -x`: it would delete the maps, which have no copy in git.
