# Knowledge library

[knowledge/](knowledge/README.md) holds the rules of the 1.27b engine: how to build abilities, items and buildings, limits, silent failures, crashes.

- **Before creating or changing a map,** read `knowledge/README.md` and the articles about what you are going to make.
- **When something does not work in the game,** start from the symptom table there, before looking for a cause on your own.
- Mind the marks: **(forum)** and **(untested)** are not proven facts.
- Add to it when the user asks, by the rules in its README. The library is public: only general engine rules, no game or level design, nothing about the user's own maps.

# Maps are not committed here

This is the public repository of the W3Kit tool. The user's own maps live in the same working folder, but they must never be committed: no sources, scripts, data, docs, references or built `.w3x` files.

- Commit only the tool itself: `src`, `tests`, `tools`, `docs`, `knowledge`, `spikes` and the demo maps in `maps/`.
- Every other top-level folder with a map stays local. This overrides the general "commit after each task" rule: finish map work without a commit.
- When starting a new map folder, add it to `.git/info/exclude`. Do not list it in `.gitignore`, which is public.
- Never use `git add -f` on map folders, and do not run `git clean -x`: it would delete the maps, which have no copy in git.
