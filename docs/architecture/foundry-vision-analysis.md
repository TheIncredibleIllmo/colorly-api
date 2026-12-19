# Analysis: Microsoft Foundry for Reading Paint Labels and for Paint Color

Asked in pendings #51: is a Microsoft Foundry service (Azure AI Foundry) a better option than the current choices for (A) **reading the text on a paint pot** to identify it in the [Existences](existences.md) scanner, and (B) **analyzing a paint's color** from the camera in [Match](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/camera-color-extraction.md)?

> **Revised after clarification (pendings #51).** The scanner only needs **the barcode number or the printed brand code** as a key to look up in our own database; it doesn't need to understand the label. With that requirement, the Foundry model's advantages (reading logos and paint names, telling text apart) don't matter: the database does the identifying, and text that isn't a code simply matches nothing. **Decision: keep Document Intelligence `prebuilt-read` for "Read code", match every OCR word (and adjacent pair) against the stored codes, and drop the per-brand regex.** Tesseract.js stays as the free on-device fallback, and the iPhone's built-in Scan Text covers manual entry for free. The analysis below is kept for the record; its recommendation for (A) applied to the broader "read the whole label" problem, not to the lookup we're building. Color (B) is unchanged and its two improvements are now part of the Match design.

**Short answer (original analysis, before the clarification)**

- **(A) Reading labels: yes, probably.** A Foundry multimodal model (for example `gpt-5.4-mini`) can return the brand, paint name and product code as structured JSON in one call. It reads the brand from the logo and tells the product code apart from volume, batch numbers and warnings. Recommended to replace Document Intelligence + per-brand regex, **after a short accuracy spike on real pots** (below).
- **(B) Paint color: no.** A language model estimates a color; it doesn't measure it. It can't do better than the pixels the phone captured, and it would add cost, latency and randomness to a step that is free, instant and works offline today. The improvements that matter for color are on the device (below).

Facts below were checked against Microsoft Learn in December 2026; prices weren't available in the sources, so cost is given as a formula plus *(verify)*.

## What's on the table

| Service | Status | What it does for us |
|---|---|---|
| Azure AI Vision — Image Analysis 4.0 "Read" | **Retiring 25 September 2028** ([migration guide](https://learn.microsoft.com/azure/ai-services/computer-vision/migration-options)) | Out |
| Azure AI Document Intelligence — `prebuilt-read` | GA, current choice in [existences.md](existences.md) | Returns every line of text in the photo; we pick the code out with `Brands.CodePattern` |
| Azure Content Understanding (Foundry Tools) | GA API `2025-11-01` | For **images** there's no OCR step: it runs *your* Foundry model deployment to fill a field schema you define, adds confidence scores, and charges a "contextualization" fee on top (about $1 per 1,000 images at the standard rate, [pricing explainer](https://learn.microsoft.com/azure/ai-services/content-understanding/pricing-explainer)) |
| Foundry Models sold by Azure (Azure OpenAI): `gpt-5.4-mini`, `gpt-5.4-nano`, `gpt-5-mini`, `gpt-5.1`, … | GA; image input + **structured outputs** (JSON schema) supported ([structured outputs](https://learn.microsoft.com/azure/foundry/openai/how-to/structured-outputs)) | Look at the photo and answer a fixed JSON schema directly |

## (A) Identifying a pot from its label

A paint label carries the brand (often only as a logo), the paint name, the product code, the volume ("17 ml"), sometimes a lot number, safety icons and text in several languages. That's what makes the current design fragile:

- **Document Intelligence returns all of that text, unlabeled.** Our code then has to guess which token is the product code with a regex per brand. "17" from "17 ml" or a lot number can look like a code, and real brand formats still have to be confirmed against actual pots ([existences.md](existences.md#verify-in-the-setup-spike)). It can't read a logo, so the brand is known only if its name is printed as text.
- **A multimodal model reads the label the way a person does.** Asked for a schema like `{ brand, paintName, productCode, confidence }`, it can use the logo for the brand, ignore the volume and lot number, and still return the paint name when the code is tiny, worn or missing.

### Comparison

| | Document Intelligence `prebuilt-read` + regex (current) | **Foundry model, structured output** (recommended) | Content Understanding custom analyzer |
|---|---|---|---|
| Output | All text lines; we extract the code | `brand`, `paintName`, `productCode`, `confidence` | Same fields as the model, plus per-field confidence and source grounding |
| Brand from logo | No | Yes | Yes |
| Uses the paint name | Not practically | Yes (fallback match by brand + name) | Yes |
| Per-brand upkeep | A regex per brand, which breaks when a brand changes its format | A prompt + schema; no per-brand rules | Schema in the analyzer |
| Determinism | High (OCR) | Lower: can misread or invent. Mitigated: output is only used as **search keys** against the catalog, never stored, and the user confirms the match | Same model underneath |
| Latency (expected) | ~1-2 s (asynchronous API, SDK waits) | ~1-3 s with a small non-reasoning model; reasoning models are slower *(measure)* | Model time + service overhead |
| Cost per photo | One "page" at the Read price *(verify)* | Image input tokens (a few hundred to ~1,500, depending on size and detail) + ~100 output tokens at the model's token price *(verify)*: expected to be a fraction of a US cent | Model tokens + ~$0.001 contextualization |
| Model lifecycle | Stable API | **Models retire on a roughly yearly cycle** (e.g. `gpt-4.1-mini` retires 14 April 2027; [schedule](https://learn.microsoft.com/azure/foundry/openai/concepts/model-retirement-schedule)). Global/Data Zone Standard deployments are auto-upgraded at retirement, so the app keeps working, but accuracy should be re-checked on every upgrade | Same as the model |
| Data handling | Processed, not stored *(confirm)* | Stateless, never used for training; content flagged by abuse monitoring may be stored for review in the resource's geography ([data privacy](https://learn.microsoft.com/azure/foundry/responsible-ai/openai/data-privacy)). Acceptable for photos of paint pots | Same |
| Where it's processed | The resource's region | "Global" deployments may process anywhere; use a **Data Zone** deployment if user photos must stay in a zone. Small-model availability differs by zone (e.g. `gpt-5.4-mini` Data Zone EU wasn't available at one point) *(check for the chosen region)* | Same |

**Content Understanding** is the managed version of the middle column: you get per-field confidence and a portal-managed schema, but you still deploy the same model, pay an extra fee, and add one more service. For a four-field schema, calling the model directly is simpler. Revisit it if we start extracting more than a few fields or want its confidence scores.

### How the recommended design would work

1. The scanner flow doesn't change for the user: **barcode first** (on the phone, free, instant); **Read label** (one photo) only when there's no known barcode; **type it** always available.
2. The API sends the cropped photo to a **Foundry model deployment** (a small, current, non-reasoning model, e.g. `gpt-5.4-mini`) with a system prompt ("You read paint-pot labels…"), the list of supported brands, and a strict JSON schema. Temperature 0. Image `detail` low or auto, depending on what the spike shows for small print.
3. The API matches the answer against the catalog **deterministically**: brand + normalized product code (exact) first, then brand + paint name through the Meilisearch paints index (typo-tolerant). Up to 10 candidates come back; the user confirms one. The model's text is never written to the database.
4. Connection uses the App Service's Managed Identity (role **Cognitive Services OpenAI User**), no key; a Foundry resource with one model deployment replaces the Document Intelligence resource, provisioned by Terraform.
5. Every call logs model name and version, token usage and whether the user accepted the top candidate (never the photo), so a model upgrade's effect on accuracy shows up in telemetry.

### The spike that decides it (half a day to a day)

Photograph about **50 real pots** across the five brands (front and back, normal room light, some worn labels). Run both pipelines on the same photos and compare:

| Metric | Bar |
|---|---|
| Correct paint ranked first | Higher wins; the model must be clearly better (e.g. ≥ 10 points) to justify the switch |
| Correct paint anywhere in the top 3 | ≥ 95 % for whichever is chosen |
| Latency p95 | ≤ 3 s |
| Cost per photo | Record it; both are expected to be well under a cent |

Keep the 50 photos and expected answers as a **regression set** and re-run it whenever the model deployment is upgraded.

## (B) Analyzing paint color

The Match feature turns a camera frame into an RGB value and finds the closest paints by ΔE (target ΔE < 5). The question is whether a Foundry model should do that analysis instead of the on-device Canvas code.

**Not recommended.** Reasons:

- **The error is in the capture, not the analysis.** Phone cameras apply automatic white balance and exposure, and room lighting shifts every color. A model receives the same already-shifted pixels the Canvas code reads; it can't recover the true color without a reference in the frame.
- **A language model guesses colors; it doesn't measure them.** Asked for a hex value, it returns a plausible-looking estimate that can vary between calls. That's incompatible with a ΔE < 5 tolerance, and we couldn't explain or reproduce a result.
- **It makes the feature worse in practice**: a network call and 1-3 s per capture instead of instant, a cost per capture, and no offline use, which the PWA design relies on ([mobile-pwa-strategy.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/mobile-pwa-strategy.md)).

What would actually improve color results (all on the device, no new service):

| Improvement | Effect | Cost |
|---|---|---|
| **Identify instead of measure** when the camera sees a paint pot: offer "Scan the pot instead" in Match, using the Existences scanner (barcode or label). An identified paint has its exact catalog color | Exact color for the common "what is this pot" case | Reuses the scanner |
| **White-reference calibration**: the user includes a white or neutral-grey card in the frame (or taps a white area); per-channel gains are computed and applied before matching | Removes most white-balance error, the main source of ΔE drift | Small client-side change, an extra tap |
| **Lock exposure and white balance** during capture, where the browser supports camera constraints (`whiteBalanceMode`, `exposureMode`) — mainly Chrome on Android *(verify iPhone support)* | Stable readings between captures | Small |

A model could still add *descriptive* labels later (for example "metallic" or "wash"), but that's a different feature, not color matching.

## Decision status

- **(A)** **Not adopted.** For a code lookup, Document Intelligence + matching every token against the database is enough, and the per-brand regex was dropped. Revisit a Foundry model only if the product ever needs to identify pots that have no readable code (by name or logo alone).
- **(B)** Keep Canvas-based color extraction. **"Scan the pot instead" and white-reference calibration are now part of the Match design** ([camera-color-extraction.md](https://github.com/TheIncredibleIllmo/colorlyb-web/blob/main/docs/camera-color-extraction.md)).

Had (A) been adopted, these docs change: [existences.md](existences.md), [scan-to-existences.md](../workflows/scan-to-existences.md), [schema.md](../database/schema.md) (drop `Brands.CodePattern`), [api-contract.md](../api/api-contract.md) (`PaintIdentifyResponse` returns the extracted brand/name/code instead of raw text lines), [terraform-strategy.md](../infrastructure/terraform-strategy.md) (Foundry resource + model deployment instead of Document Intelligence), [dev-environment-standards.md](../devops/dev-environment-standards.md) (package), [secrets-management.md](../infrastructure/secrets-management.md) and [local-development-platforms.md](../local-setup/local-development-platforms.md) (role and dev resource), the diagrams, and [testing-strategy.md](../testing/testing-strategy.md) (the regression photo set).
