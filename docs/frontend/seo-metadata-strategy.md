# SEO & Metadata

> **Scope change (pendings #49):** recipes are now private to their owner, so there are no public recipe pages to index or share. This doc used to center on shareable recipe links; it now covers the pages that are still public: the paint catalog (home / paint browse) and the camera-match page. Every recipe, Existences, favorites, account and admin route is private and must not be indexed.

## Decision: per-page `generateMetadata`, a static Open Graph image, a small sitemap, and `noindex` on private routes

Four separate, independently cheap pieces — not one big "SEO system":

### 1. Page titles and descriptions (public pages)

```typescript
// app/[locale]/(public)/page.tsx — home / paint browse
import type { Metadata } from 'next';
import { getTranslations } from 'next-intl/server';

export async function generateMetadata({ params }: { params: Promise<{ locale: string }> }): Promise<Metadata> {
  const { locale } = await params;
  const t = await getTranslations({ locale, namespace: 'seo' });

  return {
    title: t('home.title'),             // e.g. "Colorly — find paint equivalents across brands"
    description: t('home.description'),
    openGraph: {
      title: t('home.title'),
      description: t('home.description'),
      images: ['/og-default.png'],      // see "Open Graph image" below
      locale,
    },
    twitter: { card: 'summary_large_image' },
    alternates: { languages: { en: '/en', es: '/es' } },
  };
}
```

Applies to the public routes only: home/paint browse and `match`. Titles and descriptions are translated application copy (see [localization-strategy.md](i18n/localization-strategy.md)). Paint detail is a `Sidebar`/`Dialog` over the browse page, not its own route, so it has no separate metadata.

### 2. Open Graph image — one static image

A single static `/public/og-default.png` (the app's own branding/logo) is what a link to Colorly shows when pasted into a chat app or social post. There is no per-page dynamic image: the only shareable pages are the catalog and the match page, which a static brand image represents well.

### 3. Sitemap and robots

```typescript
// app/sitemap.ts
import type { MetadataRoute } from 'next';

export default function sitemap(): MetadataRoute.Sitemap {
  return ['en', 'es'].flatMap((locale) => [
    { url: `https://www.<domain>/${locale}`, priority: 1.0 },
    { url: `https://www.<domain>/${locale}/match`, priority: 0.6 },
  ]);
}
```

```typescript
// app/robots.ts
import type { MetadataRoute } from 'next';

export default function robots(): MetadataRoute.Robots {
  return {
    rules: {
      userAgent: '*',
      allow: '/',
      disallow: ['/*/recipes', '/*/existences', '/*/favorites', '/*/account', '/*/admin'],
    },
    sitemap: 'https://www.<domain>/sitemap.xml',
  };
}
```

Both are Next.js App Router file conventions (`app/sitemap.ts`, `app/robots.ts`) — no new package. The sitemap is static: it no longer queries the API for recipe ids.

### 4. `noindex` on every private route

`robots.txt` only asks crawlers not to crawl; it doesn't stop a URL that leaked somewhere from being indexed. The `(authenticated)` route group's layout therefore also sets:

```typescript
// app/[locale]/(authenticated)/layout.tsx
export const metadata: Metadata = { robots: { index: false, follow: false } };
```

These pages require a session anyway (an anonymous crawler is redirected to sign-in), so this is belt and braces.

## Locale handling

`openGraph.locale` and `alternates.languages` come from the route's `[locale]` param (see [localization-strategy.md](i18n/localization-strategy.md)), so `/es` previews as Spanish content and search engines can see the English and Spanish versions of each public page.

## What's explicitly out of scope for MVP

Structured data (`schema.org` JSON-LD for the paint catalog) and per-paint indexable pages are real SEO refinements, not required for the "a link to the app looks like something, and the public catalog is crawlable" bar this doc solves for. Revisit once there's traffic data suggesting search is a meaningful acquisition channel.
