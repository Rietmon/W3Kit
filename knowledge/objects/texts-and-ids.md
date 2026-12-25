# Texts and object codes

**About:** two mistakes in object data that break unrelated things.
**Read when:** you write descriptions, generate objects with a program or choose codes.
**Source:** a crash report and test maps in the 1.27b client, 243 existing maps with their own abilities.

## No text longer than 1023 bytes
**After a longer text the game loses the rest of the file (game).** Seen in the ability file: all abilities after the long text stopped appearing on heroes and items. Expect the same in the other object files **(untested)**.

- The limit is in **bytes of UTF-8**, not characters: about 1000 Latin or 500 Cyrillic letters. Color codes count too.
- The broken objects are not the ones with the long text but all that come after it. That is why the symptom points in the wrong direction.
- In 243 existing maps the longest text is exactly 1023 bytes, none is longer **(maps)**.
- `w3kit check` reports `TEXT_TOO_LONG`.

**How to recognize it:** a part of new abilities works and a part does not, and the border goes by the order in the file, not by type.

## No codes that differ only in letter case
**A new `ADEV` next to the stock `Adev` crashes the game at the end of loading (game).** The reason is in [map-format.md](../../docs/map-format.md#6-object-data).

- Compare with all objects of the client, not only with your own.
- A code made of digits after the first letter (`A000`) is safe.
- `w3kit check` reports `ID_CASE`.

## Other rules
- A hero code starts with a capital letter, a code of an ordinary unit with a lowercase one.
- The first letter of an ability code does not matter: it does not have to be `A`, codes with `E`, `S` and `V` work too **(game)**.
