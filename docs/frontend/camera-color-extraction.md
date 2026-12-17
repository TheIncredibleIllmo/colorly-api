# Camera Color Extraction

The MVP doc names `OpenCV.js` as the image-processing library for the camera color-match flow, and [camera-color-match.md](../workflows/camera-color-match.md) shows it as a labeled participant in the sequence diagram — but nothing anywhere describes what it actually does. This is that missing piece, and it revisits the library choice itself: OpenCV.js turns out not to be the right tool for this specific job, and neither is the Azure AI alternative that was asked about.

## What this feature actually needs

Camera color-match is not object detection, not classification, not OCR — it's "read the RGB value of the pixels the user is pointing the camera at." That's a much narrower problem than either candidate library is built for, and the narrowness is what drives the decision below.

## Decision: the browser's own Canvas API — no OpenCV.js, no Azure AI Vision

| Option | Precision | Latency | Cost | Offline | Verdict |
|---|---|---|---|---|---|
| **Canvas 2D `getImageData()`** ✅ | Exact — reads the actual captured pixel values | Instant, synchronous, no network call | Free | Works fully offline (relevant to [mobile-pwa-strategy.md](mobile-pwa-strategy.md)) | **Chosen** |
| OpenCV.js | Exact (same underlying pixel data as Canvas) | Instant, client-side | Free | Works offline | Capable, but its ~8MB WASM bundle buys nothing this feature needs — no edge detection, contour finding, or object recognition is involved, just averaging pixels in a region |
| Azure AI Vision (Image Analysis "Color" feature) | **Disqualifying**: returns a match against a fixed palette of ~12 named colors ("Red", "Teal", …) for theming/tagging use cases, not a precise RGB triplet | A network round-trip per capture — breaks the "point and get an instant result" interaction | Per-transaction cost, for every capture | Requires connectivity — directly conflicts with the PWA's offline-capable goal | Not viable for this feature |

**Azure AI Vision is disqualified on precision, not preference.** The whole pipeline downstream of this step depends on an exact RGB value: [schema.md](../database/schema.md)'s `sp_FindEquivalentPaints` converts RGB→LAB and computes ΔE against 500+ specific paints, and the MVP doc's stated accuracy bar is **ΔE < 5** — a genuinely tight perceptual tolerance. Azure's Color feature was built to answer "is this image mostly red?" for thumbnail theming, not "what is the precise RGB of this specific point," and snapping to one of ~12 named colors would blow through a ΔE-5 tolerance immediately. This isn't a close call the way a library-ergonomics choice usually is — it's the wrong tool for what the number needs to mean.

**OpenCV.js is unnecessary, not wrong.** It would work — it operates on the same raw pixel data Canvas exposes — but everything it adds beyond that (feature detection, image transforms, the whole computer-vision toolkit) goes unused for "average the pixels in a fixed on-screen box." Shipping an 8MB WASM binary to a mobile PWA (see [mobile-pwa-strategy.md](mobile-pwa-strategy.md) — install size and load time matter for an installable PWA) for a feature that only needs `ctx.getImageData()` is the kind of dependency this project's own conventions argue against elsewhere (see the repeated "don't introduce the abstraction before it's needed" rule in [backend-architecture.md](../architecture/backend-architecture.md), applied here to a library instead of a code abstraction).

## The actual pipeline

Fixed on-screen guide, not auto-detection — the user aligns the paint surface within a marked box, the same interaction model most consumer color-picker camera apps already use, and it sidesteps needing real computer vision to *find* the paint in frame:

Each capture **averages 5 frames** taken about 100 ms apart (about half a second in total) instead of using a single frame, which cuts sensor noise and flicker from artificial light:

```typescript
// features/camera-match/lib/extractColor.ts

type Rgb = { r: number; g: number; b: number };
const FRAMES = 5;
const FRAME_GAP_MS = 100;
const BUCKET_SIZE = 16; // coarser bins = more glare/shadow tolerance; used only to FIND the dominant color, not to report it

// Sample a fixed central region (the on-screen guide overlay, ~20% of frame width/height,
// centered) — not the whole frame, so background/hand clutter outside the guide never counts.
function sampleRoi(video: HTMLVideoElement, ctx: CanvasRenderingContext2D): Uint8ClampedArray {
  ctx.drawImage(video, 0, 0);
  const size = Math.min(ctx.canvas.width, ctx.canvas.height) * 0.2;
  return ctx.getImageData((ctx.canvas.width - size) / 2, (ctx.canvas.height - size) / 2, size, size).data;
}

export async function extractDominantColor(video: HTMLVideoElement): Promise<Rgb> {
  const canvas = document.createElement('canvas');
  canvas.width = video.videoWidth;
  canvas.height = video.videoHeight;
  const ctx = canvas.getContext('2d', { willReadFrequently: true })!;

  // One bucket map across all frames: each bucket keeps a count AND the running sum of its
  // real pixel values, so the result is the mean of the actual pixels in the winning bucket —
  // not the bucket's corner value, which would throw away up to 15 levels per channel.
  const buckets = new Map<string, { count: number; r: number; g: number; b: number }>();
  const frameMeans: Rgb[] = [];

  for (let f = 0; f < FRAMES; f++) {
    if (f > 0) await new Promise((resolve) => setTimeout(resolve, FRAME_GAP_MS));
    const px = sampleRoi(video, ctx);
    let sr = 0, sg = 0, sb = 0;
    for (let i = 0; i < px.length; i += 4) {
      const [r, g, b] = [px[i], px[i + 1], px[i + 2]];
      sr += r; sg += g; sb += b;
      const key = `${r >> 4},${g >> 4},${b >> 4}`; // r >> 4 === Math.floor(r / BUCKET_SIZE)
      const bucket = buckets.get(key) ?? { count: 0, r: 0, g: 0, b: 0 };
      bucket.count++; bucket.r += r; bucket.g += g; bucket.b += b;
      buckets.set(key, bucket);
    }
    const n = px.length / 4;
    frameMeans.push({ r: sr / n, g: sg / n, b: sb / n });
  }

  // The camera or the subject moved during the half second: ask the user to hold still and retry
  // rather than averaging two different things.
  if (maxSpread(frameMeans) > 12) throw new HoldStillError();

  // Mode, not a straight mean: glare and shadow pixels land in other buckets and can't drag
  // the result off target.
  const dominant = [...buckets.values()].reduce((best, b) => (b.count > best.count ? b : best));
  return { r: Math.round(dominant.r / dominant.count), g: Math.round(dominant.g / dominant.count), b: Math.round(dominant.b / dominant.count) };
}

function maxSpread(frames: Rgb[]): number {
  const channel = (k: keyof Rgb) => Math.max(...frames.map((f) => f[k])) - Math.min(...frames.map((f) => f[k]));
  return Math.max(channel('r'), channel('g'), channel('b'));
}

export class HoldStillError extends Error {}
```

```typescript
// features/camera-match/components/CameraCapture.tsx — usage
const handleCapture = async () => {
  setStep('capturing');                                   // "Hold still…" for ~0.5 s
  try {
    let color = await extractDominantColor(videoRef.current!);
    if (calibration) color = applyGains(color, calibration.gains); // see "Improvement 2" below
    setCapturedFrame(color);                              // → useCameraMatchStore, see state-management-strategy.md
    matchColor({ ...color, calibrated: !!calibration });  // → useMatchColor(), a TanStack Query mutation calling MatchColorQuery
  } catch (e) {
    if (e instanceof HoldStillError) showHoldStillHint(); else throw e;
  }
};
```

Capture now takes about half a second on the device (shown as "Hold still…" in the guide), followed by the network call to `MatchColorQuery`, whose pending state is covered by [error-handling-strategy.md](error-handling-strategy.md)'s mutation-pending pattern. Five frames of a 20% region is a few hundred thousand pixels in total, which phones handle comfortably in a few milliseconds per frame.

**Earlier version's precision bug, fixed here**: the first version of this code returned the dominant bucket's corner value (`Math.floor(c / 16) * 16`), which can be up to 15 levels off per channel, enough on its own to push a match past ΔE 5. Bucketing is now only used to *choose* the dominant color; the reported color is the mean of the real pixels in that bucket.

## How "closest" is measured: ΔE2000

Matching compares colors in CIELAB with the **CIEDE2000 (ΔE2000)** formula, not the older ΔE76 (straight-line distance in Lab). ΔE76 overstates differences in saturated colors and understates them in blues and near-greys, so it can rank the wrong paint first in exactly the colors miniature painters care about (blues, metallic greys, skin tones). ΔE2000 corrects for that and is the industry standard for "how different do these look". The calculation runs in the database (`fn_DeltaE2000`), and the same function produces both live camera matches and the precomputed brand equivalents, so a "94% match" means the same thing everywhere; see [schema.md](../database/schema.md#color-difference-δe2000).

## Improvement 1: scan the pot instead (identify, don't measure)

When the user has the **pot** in hand, measuring its color through a camera is the least accurate way to find out what it is: the label already says. Match therefore offers two modes, switched at the top of the screen:

| Mode | What happens | Accuracy |
|---|---|---|
| **Measure color** (default) | The pipeline above: sample the guide box, send RGB to `MatchColor` | Approximate — depends on light and camera |
| **Scan pot** | The same scanner as [Existences](../architecture/existences.md): barcode first (on the phone), then "Read code" (one photo, OCR), or type the code | **Exact**: the identified paint's catalog color, plus its top 3 equivalents in other brands |

The scan result shows the identified paint (swatch, name, brand, brand code) with an "Exact — identified from the pot" `Tag` instead of a confidence score, its equivalents (`GET /api/v1/paints/{id}`, the same `topEquivalencies` as the catalog detail), and, for signed-in users, **Add to Existences**. Barcode scanning and typed codes work for anonymous visitors (lookups are public); "Read code" asks anonymous users to sign in, because each OCR call is billed and rate-limited per user.

The scanner UI and lookup hooks live in `features/scanner/`, shared by Match and Existences (see [folder-structure.md](folder-structure.md)).

## Improvement 2: white-reference calibration

The main source of error in a measured color is the phone's **automatic white balance and exposure**: the same paint reads warmer under a tungsten bulb and darker in a dim room. A white reference in the same light corrects most of it, entirely on the device:

1. The user taps **Calibrate**, points the guide box at **plain white paper** (or a neutral white card) in the same light as the paint, and taps again.
2. The app samples the box, discards the brightest and darkest 10 % of pixels (glare, shadow), and averages the rest: the reference `(Rw, Gw, Bw)`.
3. It rejects an unusable reference: any channel above 250 (clipped — "too bright, move away from the light") or below 60 ("too dark"), or a reference whose channels differ by more than ~35 % ("that doesn't look white").
4. It computes per-channel gains **in linear light** that map the reference to a standard paper white (sRGB 242, about L* 95), and applies them to every later capture before matching:

```typescript
// features/camera-match/lib/calibration.ts
const toLinear = (c: number) => { const s = c / 255; return s <= 0.04045 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4; };
const toSrgb = (l: number) => Math.round(255 * Math.min(1, l <= 0.0031308 ? l * 12.92 : 1.055 * l ** (1 / 2.4) - 0.055));
const PAPER_WHITE_LINEAR = toLinear(242);

export type Gains = { r: number; g: number; b: number };

export function gainsFromReference(ref: { r: number; g: number; b: number }): Gains {
  return { r: PAPER_WHITE_LINEAR / toLinear(ref.r), g: PAPER_WHITE_LINEAR / toLinear(ref.g), b: PAPER_WHITE_LINEAR / toLinear(ref.b) };
}

export function applyGains(c: { r: number; g: number; b: number }, k: Gains) {
  return { r: toSrgb(toLinear(c.r) * k.r), g: toSrgb(toLinear(c.g) * k.g), b: toSrgb(toLinear(c.b) * k.b) };
}
```

- The gains live in `useCameraMatchStore` for the session and expire after **10 minutes** or when the user leaves Match (light changes); a "Calibrated" `Tag` shows while they're active, with **Recalibrate** next to it.
- Calibration is **optional**: without it, Match works exactly as before, and the results say "Tip: calibrate with white paper for better matches".
- Nothing changes on the server: `MatchColor` simply receives better RGB values. An optional `calibrated` flag in the request lets telemetry compare how often users accept the top match with and without calibration.
- Where the browser supports camera controls (mainly Chrome on Android), the app also **locks white balance and exposure** after calibrating (`track.applyConstraints({ advanced: [{ whiteBalanceMode: 'manual', exposureMode: 'manual' }] })`), so the camera doesn't re-adjust between the white paper and the paint. On iPhone these constraints aren't generally available *(verify)*; calibration still works, just slightly less precisely if the camera re-adjusts.

## Tuning knobs, if MVP testing shows this isn't accurate enough

Three independent levers, all cheap to adjust without touching the pipeline shape: `BUCKET_SIZE` (coarser = more glare/shadow tolerance when choosing the dominant color), `FRAMES`/`FRAME_GAP_MS` (more frames = less noise, slower capture) and ROI size (smaller = less chance of catching background, but demands steadier hands from the user). Neither requires OpenCV.js — if bucketed-mode color sampling genuinely proves insufficient after real device testing (e.g. reflective miniature paint pots causing consistent glare the bucketing doesn't handle), the next step up is still plain Canvas + a slightly more sophisticated statistical approach (e.g. discard the brightest/darkest 10% of pixels before averaging), not reaching for a computer-vision library.

## Would a Foundry vision model do better?

Analyzed in [foundry-vision-analysis.md](../architecture/foundry-vision-analysis.md#b-analyzing-paint-color): **no**. A model estimates a color from the same white-balanced, exposure-adjusted pixels this code reads; it can't measure a ΔE < 5 match and adds latency, cost per capture and an online dependency. The two improvements above (scan the pot instead, white-reference calibration) address the real error sources on the device.

## Shared camera plumbing

The Existences scanner ([existences.md](../architecture/existences.md)) uses the same rear camera, permission handling and on-screen guide box as this feature, so those live in `features/camera/` and both features import them (see [folder-structure.md](folder-structure.md)). What each does with a frame differs: this feature reads pixel colors with Canvas; the scanner decodes barcodes (and, on request, sends one cropped photo for OCR).

## What changed from the original doc

The MVP doc's `Image Processing: OpenCV.js` line becomes `Image Processing: Canvas API (native)` — see the updated tech stack in [colorly_mvp.md](../general/colorly_mvp.md). [camera-color-match.md](../workflows/camera-color-match.md)'s sequence diagram is updated to show this pipeline instead of a black-box "OpenCV.js" participant.
