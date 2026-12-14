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

## Gallery images (2026-12-14, for 0.2.0)

The preview stays a clean game shot. The extra images each carry one line of caption, because the
Workshop has no caption field and players asked what each image shows.

- The same run shoots them: 2 predator, 3 aftermath, 4 letter (an adult thrumbo killed by a warg,
  its letter open), 5 message ("Allowed 3 carcasses."), 6 the Notifications tab. Runs on a winter
  map are refused like the wrong biome, and the weather is set clear.
- The game draws the caption itself, from `PreviewScene.cs`: off-white #f2f2f2 on a flat graphite
  #2b2b2b strip (Itrium's colors, no pink: nothing in it is an action), in the game's own font,
  sized so it comes out 20 px on a 44 px strip, inset 20 px, in every finished 1280 by 720 image
  whatever its crop. A caption too long for one line fails the run.
- Each image's crop is noted in the results (screenshot pixels; the game's interface is drawn at
  1.5 times). Crop and scale with ffmpeg, not sips (sips ignores crop offsets), then store with 6
  bits per color channel to stay under 1 MB:
  `ffmpeg -i in.png -vf "crop=W:H:X:Y,scale=1280:720:flags=lanczos,lutrgb=r='bitand(val,252)':g='bitand(val,252)':b='bitand(val,252)'" -pix_fmt rgb24 out.png`
- Maps differ each run; take a few runs and pick the best image of each scene.
- The settings shot shows the explanation's hint, not one setting's explanation: the game can't be
  made to think the mouse is over a row inside a window's groups (Unity restores the real mouse at
  each group).
