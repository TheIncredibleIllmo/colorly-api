# Workflow: Harmonies and mixes

Helpers that start from a color. All are guides to try on a palette, not promises.

## Harmonies

`GET /paints/{id}/harmonies` names a target color for each role and gives the three closest paints. `?owned=true` looks only in your Existences.

| Role | Target |
|---|---|
| Shadow | 15 darker, hue turned up to 10 degrees toward blue |
| Highlight | 15 lighter, hue turned up to 10 degrees toward yellow |
| Complementary | The opposite on the painter's wheel |
| Triadic (two) | A third of the painter's wheel to each side |

A grey has no hue, so it gets only a shadow and a highlight. The rules are in `Colorly.Core/ColorHarmony.cs`.

### The painter's wheel

Painters learn a wheel where red, yellow and blue are a third apart: red faces green, blue faces orange, yellow faces purple. A screen's own wheel puts cyan opposite red, which looks wrong to a painter. `Colorly.Core/PainterWheel.cs` holds a table that turns one into the other. The web app has the same table (`src/features/color-wheel/lib/painterWheel.ts` in [colorly-web](https://github.com/TheIncredibleIllmo/colorly-web)) to draw the wheel, and tests on both sides check the same values: change both together.

## Color wheel

The wheel, its palettes (complementary, split complementary, analogous, triadic, tetradic, shades) and the brightness are worked out in the browser. The paints come from `POST /paints/match-colors` (signed in): up to 12 colors in, and for each its closest paints (`take`, 1 to 5), from the whole catalog, one brand (`brandId`) or only your Existences (`ownedOnly`). The colors picked on a [project photo](projects.md#photos) use the same route.

## Combining paints you choose

`POST /paints/mix` (signed in) takes two to six different paints with their parts (1 to 20) and answers with the estimated color and the catalog paints closest to it. A paint with no color, such as a varnish, is refused. In the app: Recipes > Mix.

## Mixes from your own paints

`POST /paints/suggest-mixes` takes a color and answers with your closest paint used alone, and up to five two-paint mixes that come closer. If none does, the list is empty and the single paint is the answer.

1. The database picks at most 100 of your paints: the 70 nearest, then the strongest, lightest and darkest.
2. Washes, inks, contrast paints, metallics, primers, fluorescents and similar ranges stay out: they do not mix the way the formula assumes (`sp_ListMixCandidates`).
3. Every pair is tried at 1:1, 2:1, 3:1 and the reverse, and compared by ΔE2000.

## How a mix is predicted

Averaging blue and yellow gives grey; real paint gives green, because each pigment absorbs light. `Colorly.Core/PaintMixer.cs` uses the Kubelka-Munk formula on the three screen channels, with a pale paint counting for more because its white pigment covers. A measured spectrum per paint would be more exact, and no brand publishes one.
