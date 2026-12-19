# User Profile Photos: Azure Blob Storage

> **Current implementation:** `POST /api/v1/users/me/avatar` is built (`Features/Users/UploadProfilePhoto.cs`, `Common/Avatars/`). Differences from the sketch below: the image library is **SkiaSharp** (MIT), not ImageSharp, whose current license is not free for every use (check it before switching back); the check reads the file's first bytes (JPEG, PNG, WebP), the size (1 KB to 5 MB) and the dimensions (200 to 10,000 pixels a side); a photo is cut to a square from the middle and turned upright from its EXIF orientation; and the blobs are `{userId}/{uploadId}-sm.webp` and `-md.webp` in the `avatars` container, with `Users.AvatarPath` = `avatars/{userId}/{uploadId}`. The API gets a storage account from the connection string `avatars` (the AppHost passes the storage emulator's) or from `Avatars:ServiceUri` with its managed identity; with neither, uploading answers 503 and the rest of the API works. The `avatar-upload` rate limit is 5 a minute per user. Erasing an account deletes the photos too. The Terraform module and the managed-identity role assignment below are not built.

> **Brand logos share this storage account** (2026-12-18), in their own public container `brand-logos` (blobs `{brandId}/{uploadId}.webp`), uploaded by an Admin through `PUT /api/v1/admin/brands/{id}/logo` and kept in `Brands.LogoUrl` as a full address. `Common/Storage/BlobStorage.cs` builds the one `BlobServiceClient` both use, from the same `avatars` connection string or `Avatars:ServiceUri`. When Terraform creates the account, it needs both containers (or lets the API create them on first upload, as it does locally) and the API's `Storage Blob Data Contributor` role on the account. See [../workflows/admin.md](../workflows/admin.md#brands-and-logos).

New MVP feature: a user can upload a profile photo. Scoped deliberately narrow per the ask — "something that represents the user identity, nothing fancy" — this is not a photo-sharing feature, so the design below optimizes for small, cheap, and simple over flexible.

## Decision: Azure Blob Storage, a dedicated storage account — not the Functions storage account

`terraform-strategy.md` already provisions a storage account for the Functions module, but that account backs the Functions runtime itself (triggers, lease blobs, `AzureWebJobsStorage`) — mixing user-facing content into it means an app-content concern and an internal-plumbing concern share lifecycle, access policy, and blast radius. A second, dedicated storage account (`avatars` container) keeps them separate at effectively zero extra cost — an Azure Storage Account itself is free to provision; cost is driven by data stored and requests, both tiny at this feature's scale (a few hundred users × two small images each).

## What gets stored: two sizes, generated once at upload

"The Blob storage can store different picture qualities" — for an avatar specifically, that means exactly two derived sizes, not an open-ended set:

| Variant | Dimensions | Used for |
|---|---|---|
| `sm` | 64×64 | Nav bar avatar and the Admin user list — the compact places an avatar renders (see [mvp-mockup-spec.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/mvp-mockup-spec.md)) |
| `md` | 256×256 | Account/profile page — the one place a larger avatar is actually visible |

Both are generated **synchronously, at upload time**, from whatever the user uploaded — not stored as a growing set of arbitrary resolutions, and not regenerated on every read. This keeps the "different qualities" requirement satisfied without turning it into a general-purpose image pipeline.

```csharp
// Features/Users/UploadProfilePhoto.cs

public record UploadProfilePhotoCommand(string UserId, IFormFile File) : ICommand; // returns the new AvatarPath

public class UploadProfilePhotoValidator : AbstractValidator<UploadProfilePhotoCommand>
{
    public UploadProfilePhotoValidator()
    {
        RuleFor(c => c.File.Length)
            .InclusiveBetween(1024, 5 * 1024 * 1024)  // 1KB - 5MB — see "Validation limits" below
            .WithMessage("Photo must be between 1KB and 5MB.");

        RuleFor(c => c.File)
            .Must(BeAnAllowedImageType)
            .WithMessage("Photo must be a JPEG, PNG, or WebP image.");
    }

    // Sniffs actual file bytes (magic numbers), never trusts the client-supplied Content-Type header —
    // see "Validate content, not just the extension" below.
    private bool BeAnAllowedImageType(IFormFile file) => ImageContentSniffer.IsAllowed(file);
}

public static class UploadProfilePhotoHandler
{
    public static async Task<Result<string>> Handle(UploadProfilePhotoCommand command, IDbConnection db, BlobServiceClient blobClient, CancellationToken ct)
    {
        using var image = await Image.LoadAsync(command.File.OpenReadStream(), ct);  // SixLabors.ImageSharp

        if (image.Width < 200 || image.Height < 200)
            return Result<string>.Failure(Error.Validation("Avatar.TooSmall", "Photo must be at least 200x200 pixels."));

        var uploadId = Guid.NewGuid().ToString("N");
        var basePath = $"avatars/{command.UserId}/{uploadId}";
        var container = blobClient.GetBlobContainerClient("avatars");

        foreach (var (suffix, size) in new[] { ("sm", 64), ("md", 256) })
        {
            using var resized = image.Clone(ctx => ctx.Resize(size, size, KnownResamplers.Lanczos3));
            using var stream = new MemoryStream();
            await resized.SaveAsWebpAsync(stream, ct);  // WebP: smaller than JPEG/PNG at equivalent quality — cheaper storage + faster loads
            stream.Position = 0;
            await container.UploadBlobAsync($"{basePath}-{suffix}.webp", stream, ct);
        }

        // sp_UpdateUserAvatar — one UPDATE, see docs/database/schema.md
        await db.ExecuteAsync(new CommandDefinition(
            "sp_UpdateUserAvatar", new { UserId = command.UserId, AvatarPath = basePath },
            commandType: CommandType.StoredProcedure, cancellationToken: ct));

        // Old blob versions are deleted, not kept — see "Replacing a photo: delete the old blobs" below.
        await DeleteOldAvatarBlobs(command.UserId, container, except: basePath, ct);

        return Result<string>.Success(basePath);
    }
}

public class UploadProfilePhotoEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/users/me/avatar", async (IFormFile file, ClaimsPrincipal user, IValidator<UploadProfilePhotoCommand> validator,
                IDbConnection db, IAvatarStore store, CancellationToken ct) => // relative — see backend-architecture.md ("API versioning")
            {
                var command = new UploadProfilePhotoCommand(user.UserId(), await ReadAsync(file, ct));
                return await validator.ProblemIfInvalidAsync(command, ct)
                    ?? (await UploadProfilePhotoHandler.Handle(command, db, store, ct)).ToHttpResult();
            })
            .RequireAuthorization()
            .DisableAntiforgery()  // multipart form upload, not a JSON body — standard Minimal API exception for file uploads
            .WithName("UploadProfilePhoto")
            .WithTags("Users")
            .Produces<string>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .WithOpenApi();
}
```

## Validation limits — chosen deliberately, not defaults

| Rule | Value | Why |
|---|---|---|
| Max file size | **5MB** | Generous enough that a modern phone photo (even un-cropped) clears it, but bounded enough that a handful of oversized uploads can't meaningfully move the storage bill — this is a Blob Storage cost control, not just a UX nicety |
| Min file size | **1KB** | Rejects a truncated/corrupt upload before it ever reaches `Image.Load` |
| Min dimensions | **200×200px** | Below this, the 256px "md" variant would be upscaling a smaller source image, producing a blurry result — reject and ask for a bigger source instead of silently upscaling |
| Allowed types | **JPEG, PNG, WebP** | Covers every common camera/phone/screenshot output; deliberately excludes... |
| Explicitly rejected | **SVG, GIF, others** | SVG can embed script content (an XSS vector if ever rendered inline rather than as an `<img src>`) — excluding it entirely is simpler and safer than sanitizing it; GIF (animation) has no place on an identity photo and its typical file size/compression profile is worse than WebP for a static image anyway |

**Validate content, not just the extension or `Content-Type` header** — both are client-supplied and trivially spoofable (a `.jpg`-named file can contain anything). The validator sniffs the actual file's magic bytes (`ImageSharp`'s own format detection, or a lightweight magic-number check) before treating it as a real image of the claimed type, same "never trust client-supplied metadata for a security-relevant decision" principle already applied to file uploads elsewhere in security-conscious apps.

**Client-side (Zod)** mirrors the same limits for instant feedback — file size and MIME type are both readable from a browser `File` object before upload — per the existing "client and backend are expected to duplicate rules" convention in [validation-strategy.md](https://github.com/TheIncredibleIllmo/colorly-web/blob/main/docs/validation-strategy.md#client-side-and-backend-validation-are-expected-to-duplicate-rules--thats-not-a-mistake). The **200×200 minimum-dimension check still needs the backend as the real boundary** (a client check can be bypassed by a direct API call), though a client-side check via `Image()`/`createImageBitmap()` is worth adding too, for the same instant-feedback reason.

## Replacing a photo: delete the old blobs, don't keep history

When a user uploads a new photo, the previous `sm`/`md` blobs are deleted outright (`DeleteOldAvatarBlobs` above), not retained. This is a deliberate contrast with the "everything is soft-deleted" rule elsewhere in this project ([schema.md](../database/schema.md#soft-delete-audit-what-gets-one-what-doesnt)): that rule is about **user-generated content and account state** (a recipe, a user) where an audit trail or recoverability has real value. A profile photo has neither — there's no product reason to keep someone's third-previous avatar around, and doing so would mean unbounded storage growth per active user for a feature explicitly asked to stay cheap. The `Users.AvatarPath` column is overwritten (not soft-deleted/versioned) for the same reason.

## Access: public-read blobs, no SAS tokens, no CDN

| Option | Complexity | Cost | Verdict |
|---|---|---|---|
| **Public-read blob access on the `avatars` container** ✅ | None — a plain `https://{account}.blob.core.windows.net/avatars/{path}-sm.webp` URL, cacheable by the browser | No extra cost | Avatars aren't sensitive, and since the community features were removed (pendings #49) an avatar is only shown to its owner and to Admins. The blob path contains a random `uploadId`, so a URL can't be guessed; a SAS token would protect very little |
| Private container + backend-issued SAS tokens | Real complexity — every avatar URL needs a token, tokens expire and need refreshing, an extra round-trip per image | Same storage cost, added compute for token issuance | Solves a problem this feature doesn't have; would make sense for genuinely private images, which avatars aren't |
| Azure CDN in front of the storage account | Low, but a new resource to provision and pay for | Added monthly cost for a traffic volume (a few hundred users' small avatar images) too small to need edge caching | Explicitly skipped per "don't spend too much on Azure" — Blob Storage's own bandwidth cost at this scale is negligible, and the browser's own HTTP cache handles repeat views of the same avatar within a session fine without a CDN in front |

`container.SetAccessPolicy(PublicAccessType.Blob)` (blob-level public read, not container-level listing) — a URL can only be found by someone who already has it (the `uploadId` is a random GUID), and there's nothing sensitive in an avatar image itself. Revisit (private container + short-lived SAS URLs) if avatars ever need to be truly private.

### Local development: `GET /api/v1/media/{container}/{blob}`

The local storage emulator's address is `http://127.0.0.1:{port}/devstoreaccount1/...`. It only exists on the developer's computer, and its port changes at every start, so a phone (reaching the app through a tunnel, see `colorly-web/docs/testing-on-a-phone.md`) cannot load it, and a stored address goes stale after a restart. The API therefore has an anonymous route that streams a picture from storage: `GET /api/v1/media/avatars/{userId}/{uploadId}-sm.webp` or `/media/brand-logos/{brandId}/{uploadId}.webp`. Only those two containers can be read, by a plain name (no `..`, no leading slash). The web app rewrites an emulator address to this route (`mediaUrl` in `colorly-web/src/lib/media-url.ts`); a real storage address is loaded directly, as before.

## Cost control: storage tiering

- **Hot tier by default** — avatars are read frequently (every page that shows a username), so Hot is the correct tier, not a cost-saving measure to second-guess.
- **`Standard_LRS` redundancy** (locally redundant), not geo-redundant — losing an avatar is a "re-upload it" inconvenience for the user, not a data-loss incident; this matches the same reasoning [terraform-strategy.md](../infrastructure/terraform-strategy.md) already applies to dev SQL backups (`GeoZone` only for prod, where the *data* actually matters — an avatar isn't in that category even in prod).
- **Lifecycle rule**: not needed for MVP. Old blobs are deleted immediately on replacement (above), so there's no accumulating "cold, unreferenced data" for a lifecycle policy to clean up the way there might be for, say, upload staging areas.

```hcl
# infra/terraform/modules/avatar-storage/main.tf
resource "azurerm_storage_account" "avatars" {
  name                     = "colorlyavatars${var.environment}"
  resource_group_name      = var.resource_group_name
  location                 = var.location
  account_tier             = "Standard"
  account_replication_type = "LRS"          # locally redundant — see "Cost control" above
  access_tier               = "Hot"
  min_tls_version           = "TLS1_2"
}

resource "azurerm_storage_container" "avatars" {
  name                  = "avatars"
  storage_account_name  = azurerm_storage_account.avatars.name
  container_access_type = "blob"            # public read on blobs, no container listing — see "Access" above
}
```

The API connects via the same App Service managed identity already used for SQL and Key Vault (`Storage Blob Data Contributor` role assignment on this storage account) — one more resource the existing identity does double duty on, not a new credential (same reasoning as the managed-identity SQL connection in [terraform-strategy.md](../infrastructure/terraform-strategy.md#least-privilege-database-access-managed-identity-not-the-aad-admin)).

## Schema

`Users.AvatarPath` (added — see [schema.md](../database/schema.md)) stores the base path only (`avatars/{userId}/{uploadId}`); the frontend/`UserDto` constructs both variant URLs by appending `-sm.webp`/`-md.webp` plus the storage account's base URL, so no second column is needed for the second size.

## Package

`SixLabors.ImageSharp` for server-side resize/re-encode (Apache-2.0-licensed as of the version this project would pin — confirm the exact version's license before adding, since ImageSharp's licensing has changed across major versions) and `Azure.Storage.Blobs` for the blob client, both added to `Directory.Packages.props` per [dev-environment-standards.md](../devops/dev-environment-standards.md).
