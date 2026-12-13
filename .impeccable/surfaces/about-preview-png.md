---
version: 2
slug: 'about-preview-png'
primary_target: 'About/Preview.png'
related_targets: ['Tests/InGame/Source/PreviewScene.cs', 'scripts/test-in-game.sh']
---

# Steam Workshop preview image (About/Preview.png)

Scope: one raster, 1280 by 720 and under Steam's 1 MB limit, shown on the Workshop item page, in
Workshop search results at thumbnail size, and in the game's own mod list.

## Direction (2026-12-13, replaces "The rot ruler")

A screenshot the game takes of itself, not a drawing. RimWorld players called the designed preview
"AI slop" and asked for real gallery images; the owner chose a game screenshot instead.

- `scripts/test-in-game.sh --preview` builds the scenes in the test copy of the game (a temperate
  forest map; rerun until the map comes up temperate) and saves the screenshots in
  `.test-data/Screenshots`. Keep the game window uncovered while it runs: macOS doesn't draw a
  covered window, and nothing is saved.
- The preview is the hauling scene with Gleaner's alert list open (`gleaner-1-haul-*-list.png`),
  cropped from x 560, 1360 by 765, scaled to 1280 by 720, and stored with 6 bits per color channel
  so it stays under 1 MB.
- No overlay, title or frame: the Workshop shows the name under the thumbnail.
- The predator and aftermath scenes are extra Workshop images, added by hand on the item page; the
  upload script sends only this preview.
