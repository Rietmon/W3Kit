# Crashes

**About:** where the game leaves a crash report and how to use it.
**Read when:** the game closes with an error window.
**Source:** crashes of the 1.27b client on Windows 11.

## Where the report is
`%TEMP%\BlizzardError\<date and time>\Crash.txt` **(game)**. The `Errors` folder of the game and the Windows event log can be empty. The number from the error window is not written to the file, find the report by time.

## What to read
- **The exception and the address.** The address minus the base of `Game.dll` from the list of modules in the same file gives a position that does not change between runs. Equal positions in two reports mean the same crash.
- **The moment** narrows the search. Only the second row is a confirmed case, the rest is where to start:

| Moment | Check first |
|---|---|
| the map is not in the list or does not open | the archive and `w3i`, `w3kit check --all` |
| at the very end of loading | object data: [codes that differ only in letter case](../objects/texts-and-ids.md) |
| in the first second | windows created during [initialization](../script/threads.md) |
| at a certain action | the last ability, model or item that appeared |

## How to narrow it down
1. Run `w3kit check --all`: known causes are found without the game.
2. Build a copy with half of the custom objects, then a half of that half.
3. After the fix add a rule to the checker, if the mistake can be seen in the data.
