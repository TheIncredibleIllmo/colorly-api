# C4 Level 1: System Context

Unchanged from the original MVP doc — moved here so diagrams live in one place. See [../docs/README.md](../README.md) for the full doc index.

```mermaid
graph TB
    User["👤 Painter User"]
    PaintApp["🎨 Colorlyb<br/>(Web App / PWA)"]
    BackendAPI["⚙️ .NET 10 Backend<br/>(REST API)"]
    DB["💾 SQL Server<br/>(Paint Database)"]
    DocIntel["🤖 Azure AI Document Intelligence<br/>(OCR of paint brand codes)"]
    ExternalAPI["📊 Warhammer 40K API<br/>(Faction data)"]

    User -->|Uses| PaintApp
    PaintApp -->|REST API| BackendAPI
    BackendAPI -->|Queries| DB
    BackendAPI -->|Calls| DocIntel
    BackendAPI -->|Calls| ExternalAPI
```

The only change from the original: "Web App" is annotated "Web App / PWA" — see [colorlyb-web/docs/mobile-pwa-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/mobile-pwa-strategy.md).

The label-OCR box, marked "Future" in the original doc, is now real: the Existences scanner reads printed brand codes through Azure AI Document Intelligence (see [existences.md](../architecture/existences.md)). Azure AI Vision's Image Analysis OCR was not used because it retires on 25 September 2028.
