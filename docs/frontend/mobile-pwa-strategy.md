# Mobile Strategy: Responsive PWA

Resolves pendings #16 ("mobile version or web app that can be used from phone. I need advice").

## Decision: installable PWA on the existing Next.js app, native app deferred

| Option | Timeline cost | Chosen? |
|---|---|---|
| **Responsive PWA** ✅ | None beyond the existing 8-10 week plan — same Next.js codebase | Yes, for MVP |
| React Native | New codebase (or Expo-shared components), separate release process, doubles frontend surface for a 1-2 person team | Post-MVP |
| .NET MAUI | Single C# codebase with the backend, but the frontend developer's skillset is Next.js/React, not XAML/MAUI | Post-MVP, only if team composition changes |

This directly overturns the original doc's "NOT in MVP: Mobile app... Offline-first PWA (nice-to-have)" line — given the core feature (camera color-matching) is inherently a phone-first use case, treating installability as a stretch goal undersells how central mobile use actually is to this product. The revision: a phone-installable PWA moves from "nice-to-have" into core MVP scope, while a *native* app (React Native/MAUI) stays deferred.

## What "PWA" adds concretely

- **Web app manifest** (`manifest.json`) — name, icons, `display: standalone`, theme color — so "Add to Home Screen" produces an app-like icon and launch experience instead of a bookmarked browser tab.
- **Service worker** — caches the app shell and static assets so the UI loads instantly on repeat visits; caches the last-viewed paint list and the user's own recipes for offline viewing (not offline *editing* — that's a real feature with sync-conflict complexity, correctly left out per the original doc's limitations list).
- **Camera access**: already works today via the browser's `getUserMedia` API — no native camera API integration needed; this is precisely why PWA is viable for this app's signature feature specifically, not just a generic mobile-web fallback.

## Why not native for MVP

The team is one full-stack .NET dev and one React/Next.js dev (or one full-stack dev doing both). React Native (even with Expo sharing some component code) is still a second application to build, test (a second E2E surface — see [../testing/testing-strategy.md](../testing/testing-strategy.md)), and release through app stores, which has its own review/approval latency outside the team's control. None of that fits an 8-10 week timeline. A PWA installs instantly, updates instantly (no app store review), and reuses 100% of the existing frontend code and tests.

## What changes in the roadmap

Add to Phase 4 (Polish, weeks 9-10) in the main MVP doc: "PWA manifest + service worker + Lighthouse PWA audit" as an explicit deliverable, replacing the vague "mobile responsive design" bullet that was already there — responsive layout alone doesn't get you an installable app; the manifest + service worker are the concrete artifacts that do.

## Camera color-match is phone-only, not just phone-first

This started as "mobile is the primary design target" for `/match`, but it's stronger than that: the live capture UI now only renders on a phone-class device at all — desktop gets a QR hand-off screen instead of a redesigned copy of the same capture experience. A laptop's fixed, front-facing webcam was never a workable way to hold a paint pot up to the camera, so there's no responsive "desktop version" of this screen worth building. See [camera-color-match.md](../workflows/camera-color-match.md#mobile-only-this-flow-never-renders-on-desktop) for the device-detection gate and [mvp-mockup-spec.md](mvp-mockup-spec.md#2-camera-color-match--localematch) for the hand-off screen's design. This is a direct consequence of the phone-first reasoning above, just carried one step further — not a separate decision.

## The Existences scanner is phone-only too

The scanner that adds paints to Existences (by barcode or printed brand code, see [existences.md](../architecture/existences.md)) follows the same rule as Match: live camera on phones, manual entry plus a QR hand-off on desktop. Barcode decoding runs entirely on the phone, including on iPhones, where Safari has no built-in `BarcodeDetector` and a self-hosted WebAssembly decoder is loaded the first time the scanner opens. Offline, the camera and decoder still work but the paint lookup needs the network, so the scanner says so instead of failing silently.

## Revisit trigger for native

If usage data post-launch shows painters wanting push notifications (for example, "your recipe conversion is ready" while the app is closed) or background camera-based features a PWA genuinely can't do well on iOS Safari (which has historically lagged on PWA capability vs. Android Chrome), that's the signal to scope a React Native app as a dedicated post-MVP project — not before there's evidence the PWA's gaps are actually blocking users.

