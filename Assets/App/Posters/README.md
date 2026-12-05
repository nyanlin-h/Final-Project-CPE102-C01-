# Calibration posters: these work

ARCore recognises these six A4 posters. When the phone sees one, the map snaps into place on the real building.

**Tested on a real Android phone (5 Dec 2026):** pointing it at `KMUTT_F10_A` (shown on a monitor) gave "Aligned: yes (floor 10, from image)".

| File | ARCore score (`arcoreimg eval-img`, 0–100, 75+ is good) |
|---|---|
| `KMUTT_F10_A/B/C.jpg`, `KMUTT_F11_A/B/C.jpg` | 90–100 each |

For comparison, the room-sign photos in `Assets/KMUTT_ARNav/` score **0–40** and ARCore rejects them ("not enough keypoints"). The signs are mostly flat blue, have few characters, and sit behind glossy glass. Better photos won't fix that, so use posters.

## Why these work

- Lots of sharp, high-contrast corners spread over the whole page.
- No large flat areas, no repeating patterns, no symmetry.
- Every poster is different (each one comes from its own random seed).

## Printing and hanging

- Print at **100% scale on A4**, with no "fit to page". The app assumes 21.0 × 29.7 cm, and a different size puts the map at the wrong distance.
- Matte paper works better than glossy, because reflections hide the corners ARCore looks for.
- Hang them flat at about eye height, somewhere with even light.
- Ask the department for permission before putting them up.

## Before a poster actually aligns the map on site

The app needs to know where each poster hangs in the building. Right now the markers `Poster_F10_A` and `Poster_F11_A` (under `BuildingMap` in the scene) are at **placeholder positions**, and B and C have no marker yet. After hanging a poster, measure its spot and move or add its marker. Coordinate with the map team, who own the map.

## Files

- `KMUTT_PosterLibrary.asset`: the reference image library used by `ARTrackedImageManager` in the scene. Image names must match the marker setup in `MapAligner` (for example `KMUTT_F10_A` → `Poster_F10_A`).
- `make_posters.py`: regenerates the posters exactly (Python + Pillow). Seeds: F10-A 1000, F10-B 1001, F10-C 2002, F11-A 1003, F11-B 1004, F11-C 1005. The font paths at the top are for Linux; on Windows, point them at any bold and regular `.ttf` font.
- Making a new poster? Check it with `arcoreimg eval-img --input_image_path=<file>` (the tool comes with the ARCore SDK) and only use it if it scores 75 or more.

**Keep any image library in a folder that sorts before `Assets/KMUTT_ARNav/`, like this one.** When ARCore builds the libraries it stops at the first one that fails (currently `KMUTT_SignLibrary`), and any library after that ends up empty. See `DEVICE_BUILD_STATUS.md` §3.4.
