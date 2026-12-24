# Workflow: User Matches Paint via Camera

This is how a user finds equivalent paints: take an image of a color and get the closest paints in the catalog. They are worked out at that moment, from the paints an Admin has [imported](database-seeding.md). Nothing is calculated ahead of time.

Moved from the original MVP doc; updated to route through the Wolverine pipeline ([../docs/architecture/backend-architecture.md](../architecture/backend-architecture.md)) instead of a direct service call, and to note the Playwright coverage for this exact flow ([../docs/testing/testing-strategy.md](../testing/testing-strategy.md)). Color extraction updated from the originally-named OpenCV.js to the native Canvas API — see [colorly-web/docs/camera-color-extraction.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/camera-color-extraction.md) for why.

> **Current implementation:** `POST /api/v1/paints/match-color` (`{ r, g, b }`, top 10 matches across brands) and the `colorly-web` Match screen (Measure color with white-paper calibration + Scan pot + desktop QR hand-off) are built and verified on a phone via Dev Tunnel. A `calibrated` flag is ignored until telemetry exists; server-side color-match caching and white-balance/exposure track lock are not built yet.

## Mobile-only: this flow never renders on desktop

The diagram below is the phone flow — the only device this feature's live-capture UI targets. A laptop's built-in webcam is front-facing and fixed in position, built for arm's-length video calls, not for holding a small paint pot up close and steady; the interaction this feature depends on (aligning a physical object inside an on-screen guide) assumes a handheld rear camera. Building and maintaining a desktop capture UI would be effort spent polishing an interaction almost nobody can actually use well.

**Where the split happens**: before anything in the diagram below runs, `/[locale]/match` checks the device and branches:

```typescript
// app/[locale]/match/page.tsx — routing decision, before any camera code loads
const isPhoneClass = isMobileUserAgent() || matchMedia('(pointer: coarse) and (max-width: 767px)').matches;

return isPhoneClass ? <CameraCapture /> : <MatchHandoff />; // MatchHandoff: QR code → same URL, see mvp-mockup-spec.md
```

- **`isPhoneClass` check, not a `getUserMedia` capability probe.** A laptop with a webcam *can* satisfy `getUserMedia` — capability alone doesn't tell you whether pointing that camera at a paint pot is a workable interaction. The gate is about the physical camera/ergonomics, not whether the API exists, so it's a coarse device/pointer check, not a feature-detection one.
- **`MatchHandoff` never calls `getUserMedia`.** This isn't a graceful-degradation fallback after a permission failure — the camera API is never touched on desktop at all. See [mvp-mockup-spec.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/mvp-mockup-spec.md#2-camera-color-match--localematch) for the hand-off screen's layout (a QR code linking to the same locale-prefixed `/match` URL, plus a "Browse paints instead" escape hatch) and states.
- **Why PWA-installability matters here**: [mobile-pwa-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/mobile-pwa-strategy.md) already treats this feature as the reason mobile installability is core MVP scope, not a stretch goal — restricting the live capture UI to phones is the same reasoning applied one level further down, at the single screen that actually needs a camera.

The rest of this doc — the diagram, the endpoint pipeline, the Playwright coverage — describes the phone-class path only.

```mermaid
sequenceDiagram
    participant User
    participant App as NextJS App
    participant Canvas as Canvas API (extractDominantColor)
    participant API as .NET Backend
    participant Pipeline as Endpoint (validator + handler)
    participant DB as SQL Server
    participant Cache as Redis

    User->>App: Opens Camera Match page (mode: Measure color)
    opt White-reference calibration (optional, valid 10 minutes)
        User->>App: Calibrate → points guide at white paper → Set white
        App->>Canvas: Sample ROI, trim brightest/darkest 10 %
        Canvas->>App: Reference RGB → per-channel gains (linear light), lock WB/exposure where supported
    end
    User->>App: Points camera at the paint, aligns within on-screen guide
    App->>Canvas: Capture 5 frames ~100 ms apart ("Hold still…") + sample fixed ROI
    Canvas->>App: Returns mode-bucketed dominant RGB (gains applied if calibrated)

    App->>API: POST /api/v1/paints/match-color {r, g, b, calibrated}
    API->>Pipeline: MatchColorHandler.Handle(query)
    Pipeline->>Pipeline: Validation → SQL retry policy (traced)

    Pipeline->>Cache: The colors of every paint
    alt Not in memory
        Cache->>DB: EXEC sp_ListPaintColors
        DB-->>Cache: Every paint that has a color
    end
    Pipeline->>Pipeline: Convert RGB→LAB, calculate ΔE2000 for all paints,<br/>keep 10 of the closest (spread over brands)

    Pipeline-->>API: PaintMatchDto[]
    API-->>App: [{ PaintId, Brand, Name, DeltaE, Confidence, MatchQuality }]
    App->>App: Render match list with confidence %

    User->>App: Taps "Add to Recipe"
    App->>App: Add paint to recipe state (Zustand)
    User->>App: Saves recipe
    App->>API: POST /api/v1/recipes { name, ingredients[] }
    API->>Pipeline: CreateRecipeHandler.Handle(command)
    Pipeline->>DB: EXEC sp_CreatePaintRecipe
    DB-->>Pipeline: RecipeId
    Pipeline-->>API: RecipeDto
    API-->>App: {id, createdAt}
    App->>App: Show confirmation toast
```

Matching and saving a recipe both need a signed-in user (see [recipes.md](recipes.md)).

**One brand never fills the list.** Every brand's closest paint is taken first, then every brand's second closest, until the list is full; the result is shown nearest first. With six brands, a list of 10 holds one or two of each. A brand's closest paint can therefore be a poor match: it says so, and it sits at the end. The same rule is used for similar paints, harmonies, the color wheel, project photos and mixes (`CatalogColors.Nearest`). Looking in one brand, the list is simply its closest paints.

**When nothing is very close**, the closest paints are still returned. If the first one is a `PoorMatch` (ΔE above 5), the app shows a "no close match" note.

**Scan pot mode** skips everything above: when the user has the pot in hand, Match switches to the Existences scanner (barcode, then "Read code", then typing) and shows the identified paint's exact catalog color and its top 3 equivalents instead of measured matches — see [scan-to-existences.md](scan-to-existences.md) for that flow and [camera-color-extraction.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/camera-color-extraction.md#improvement-1-scan-the-pot-instead-identify-dont-measure) for why.

Covered end-to-end by the P0 Playwright scenario in [../docs/testing/testing-strategy.md](../testing/testing-strategy.md) using a synthetic `getUserMedia` video track.
