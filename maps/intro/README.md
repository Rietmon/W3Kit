# The Shrine

![The Shrine](../../docs/img/shrine.jpg)

A small scene that shows how to bring your own files into a map: a model, an icon, sounds and a voiced intro.

- **Model:** the shrine is an OBJ file with textures and a band in the player color.
- **Icon:** a PNG becomes the button of the Crystal Shard ability, w3kit makes the dimmed version itself.
- **Intro:** a camera flight and three voiced lines with portraits. Esc skips it.

## Build
```powershell
node maps/intro/make.mjs
```
The map appears in `out/w3kit-intro.w3x`, the generated files in `out/intro-art/`.

## What is where
| File | Contents |
|---|---|
| [make.mjs](make.mjs) | the map: terrain, objects, units, cameras, the intro |
| [assets.mjs](assets.mjs) | generates the textures, the model, the chime and the voice |

The voice is a standard Windows one, English if it is installed. To use your own files, put their paths into `asset.add`, `icon.add` and `sound.add` in `make.mjs`.
