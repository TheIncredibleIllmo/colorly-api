# Testing Strategy

Resolves pendings #4 ("Playwright for E2E tests"). Backend unit/integration test examples and frontend component test examples are moved here from the original MVP doc; Playwright is added as the new E2E layer on top.

## Test pyramid

| Layer | Tool | Scope |
|---|---|---|
| Unit | xUnit + Moq | Wolverine command/query handlers (static methods — called directly as plain functions), color-math helpers, pure logic |
| Architecture | xUnit + `NetArchTest.Rules` | Enforces the Vertical Slice/CQRS boundaries as a compiled, CI-gated rule instead of a code-review convention |
| Integration | xUnit + `Testcontainers.MsSql` + `Testcontainers.Redis` + `WebApplicationFactory` | Full HTTP request → Wolverine → real SQL Server container → stored procedure, and real Redis container for cache behavior; no mocked database or cache |
| Component | Vitest + React Testing Library | Individual React components in isolation |
| End-to-end | **Playwright** | Full user journeys through the real browser against a running frontend + backend |

## Why Playwright specifically

Vitest/RTL tests a component in isolation; neither of the original doc's test layers exercised a full user journey (open camera match page → simulate a color capture → see match results → add to recipe → save) through an actual browser. Playwright fills exactly that gap, and its built-in `page.evaluate`/mocked `getUserMedia` support makes it practical to test the camera color-matching flow without an actual physical camera — a fake video track can be fed in as the camera input.

## Playwright test scope for this MVP

| Journey | Priority |
|---|---|
| Search paints by brand/name, view results | P0 |
| Camera color match (mocked video input) → view ranked matches | P0 — this is the app's core differentiator |
| Match calibration: synthetic stream shows a warm-tinted white card, then the same tint over a known paint color → after **Set white**, the corrected RGB is within ΔE 2 of the paint's catalog color (and outside it without calibration) | P1 — see [../frontend/camera-color-extraction.md](../frontend/camera-color-extraction.md#improvement-2-white-reference-calibration) |
| Match "Scan pot" mode: synthetic stream with a rendered EAN-13 → exact paint shown with its top equivalents | P1 |
| Create a recipe, add ingredients, save | P0 |
| View My Recipes, open one, edit and delete it | P1 |
| Scan a pot into Existences: a synthetic camera stream showing a rendered EAN-13 → result card → Add → row shows swatch, name, brand, brand code; then remove it with the left trash icon and favorite another with the heart | P1 — exercises the WebAssembly decoder path, see [../architecture/existences.md](../architecture/existences.md) |
| Existences "Read code" with OCR stubbed (Playwright route-intercepts `POST /paints/identify`; the real Document Intelligence call is covered by an integration test with a fake client) | P2 |
| Convert recipe to target brand, compare side-by-side | P1 |
| Log in / log out via Entra External ID (test tenant) | P0 — see [../auth/authentication-strategy.md](../auth/authentication-strategy.md) |
| Favorite a paint from search, see it in Favorites, unfavorite it | P1 |
| Another user's recipe id returns "not found" (sign in as user B, open user A's recipe URL) | P1 — the owner-only rule, see [../database/schema.md](../database/schema.md#recipe-visibility-owner-only) |
| Switch language via the UI switcher, verify a known string renders in Spanish and the URL updates to `/es/` | P1 — exercises `next-intl`, see [../i18n/localization-strategy.md](../frontend/i18n/localization-strategy.md) |
| First authenticated visit shows the onboarding tour; "Skip" persists across reload; replaying via the menu reopens it regardless of prior state | P2 — see [../frontend/onboarding-strategy.md](../frontend/onboarding-strategy.md) |

Example:

```typescript
// e2e/camera-match.spec.ts
import { test, expect } from '@playwright/test';

test('camera color match returns ranked results', async ({ page }) => {
  await page.goto('/match');

  // Feed a synthetic video track instead of a real camera
  await page.evaluate(() => {
    const canvas = document.createElement('canvas');
    canvas.width = 100; canvas.height = 100;
    const ctx = canvas.getContext('2d')!;
    ctx.fillStyle = '#A8A8A8'; // Leadbelcher-ish grey
    ctx.fillRect(0, 0, 100, 100);
    const stream = canvas.captureStream();
    (window as any).__mockCameraStream = stream;
  });

  await page.getByRole('button', { name: 'Start Camera Match' }).click();
  await page.getByRole('button', { name: 'Capture' }).click();

  await expect(page.getByTestId('match-result')).toContainText('Leadbelcher');
  await expect(page.getByTestId('confidence-score')).toBeVisible();
});
```

Playwright runs against the .NET Aspire-orchestrated full stack locally (see [../architecture/dotnet-aspire.md](../architecture/dotnet-aspire.md)) and against the `dev` environment in CI, as a dedicated stage after unit/integration tests pass — see [../devops/ci-cd-strategy.md](../devops/ci-cd-strategy.md).

## Backend test projects

Two xUnit projects, split by what they need to run, not by `Features/` area:

| Project | Contains | Needs |
|---|---|---|
| `Colorly.Api.Tests` | Unit tests (one per use case's Command/Handler) + `Architecture/` (NetArchTest, below) | Nothing external — fast, runs on every save |
| `Colorly.Api.IntegrationTests` | Full HTTP → Wolverine → real SQL Server and Redis containers → stored procedure / cache | `Testcontainers.MsSql`, `Testcontainers.Redis`, `WebApplicationFactory`, **a running Docker-compatible container runtime** (see below) |

> **Current state:** `Colorly.Api.Tests` exists and holds unit tests for the validators (paints, recipes, lookup, match color, paint filters) and for the `Colorly.Core` helpers (`Gtin`, `HexColor`, `BrandCodes`, `VallejoBarcodes`, `ImageInfo`, `PaintFields`). It has no handler tests: handlers call Dapper and a stored procedure, which the integration tests cover against a real SQL Server. **Not built yet:** the `Architecture/` NetArchTest rules, and the Redis container (the catalog cache is an in-memory `HybridCache`; no Redis is wired in yet). `./scripts/test.sh` runs the unit tests first, then the integration tests.

### Requirements to run functional tests (Testcontainers)

Functional tests (`Colorly.Api.IntegrationTests`, plus the Playwright E2E layer when run against a local Aspire stack) depend on [Testcontainers](https://dotnet.testcontainers.org/) to start disposable SQL Server and Redis containers per test run. Before running them:

- **A container runtime must be running** — Docker Desktop on macOS/Windows (see [../devops/ide-setup-macos.md](../devops/ide-setup-macos.md#prerequisites)), or the Docker Engine on Linux/CI. Testcontainers talks to the Docker API; if the daemon isn't reachable, the tests fail at fixture startup rather than being skipped.
- **Meilisearch** runs as a throwaway container too (`getmeili/meilisearch`, started through the generic container builder in `MeilisearchFixture`). Tests that are not about search leave `Meilisearch:Url` empty, so they run on the SQL fallback; `PaintSearchTests` empties and fills the index itself.
- **The `Testcontainers.MsSql` and `Testcontainers.Redis` NuGet packages** are referenced by `Colorly.Api.IntegrationTests` (version pinned centrally — see [../devops/dev-environment-standards.md](../devops/dev-environment-standards.md)).
- **Image pull access** to `mcr.microsoft.com/mssql/server` (the first run downloads the image; later runs use the local cache). On Apple Silicon it runs under x86 emulation, so expect a slower first start.
- **Image pull access to `redis`** (pin the tag to match the version Aspire's `AddRedis()` and production use, so tests exercise the same Redis). It is small and starts in about a second.
- **Sufficient resources** — SQL Server needs at least 2 GB of memory allocated to the container runtime; Redis adds negligible overhead.
- **Flyway migrations are applied to the container** at fixture startup, so the schema and stored procedures under test match what ships (see [../database/migration-strategy.md](../database/migration-strategy.md)).
- **Fixture wiring**: both containers start in parallel in the shared `WebApplicationFactory` fixture, and their connection strings override the API's `ConnectionStrings:cache` and SQL settings, so `IDistributedCache` hits the real Redis (see [../architecture/caching-strategy.md](../architecture/caching-strategy.md)).

Use the Redis container wherever cache behavior is part of what's under test: key naming, serialization, TTL expiry, and the fallback-to-database path when the cache is unavailable (stop the container mid-test; see [../architecture/resiliency.md](../architecture/resiliency.md)). Handler unit tests in `Colorly.Api.Tests` may keep using an in-memory `IDistributedCache`.

Unit and architecture tests (`Colorly.Api.Tests`) need none of this and run without Docker.

Within `Colorly.Api.Tests`, structure mirrors `Features/` 1:1 — since each use case is one file (see [../architecture/backend-architecture.md](../architecture/backend-architecture.md)), its test is one file at the matching relative path, not a folder:

```csharp
// Colorly.Api.Tests/Features/Paints/MatchColorTests.cs
public class MatchColorTests
{
    [Fact]
    public async Task Handle_WithPerfectMatch_ReturnsConfidence100()
    {
        // Arrange
        var paint1 = new Paint { Id = 1, Name = "Red", RgbR = 255, RgbG = 0, RgbB = 0 };
        var paint2 = new Paint { Id = 2, Name = "Scarlet", RgbR = 255, RgbG = 0, RgbB = 0 }; // Identical

        // Act — handler under test calls the stored procedure via Dapper;
        // see docs/architecture/backend-architecture.md for the handler shape
        var results = await _handler.Handle(new MatchColorQuery { R = 255, G = 0, B = 0 }, CancellationToken.None);

        // Assert
        Assert.NotEmpty(results);
        Assert.True(results[0].Confidence >= 99);
    }

    [Fact]
    public async Task Handle_WhenNothingIsClose_ReturnsTheClosestMarkedPoor()
    {
        var results = await _handler.Handle(new MatchColorQuery { R = 0, G = 255, B = 0 }, CancellationToken.None);

        Assert.Equal("PoorMatch", results[0].MatchQuality);
    }
}
```

**`fn_DeltaE2000`** runs in `Colorly.Api.IntegrationTests` (it lives in SQL) against the 34 reference color pairs published with the CIEDE2000 test data (Sharma, Wu & Dalal, 2005), asserting each result to 4 decimal places — the classic pitfalls (hue angle wrap-around, the mean-hue case at 180°) are exactly what those pairs cover. **Frame averaging** (`extractDominantColor`) gets a Vitest test with synthetic frames: noise averages out, a moving subject throws `HoldStillError`, and the reported color is the mean of the winning bucket, not its corner. **Calibration math** (`gainsFromReference`/`applyGains`: a tinted white maps to paper white; clipped/dark/non-white references are rejected) is covered by Vitest unit tests on the web side. **Barcode normalization** (`BarcodeNormalizer`: UPC-A → EAN-13, UPC-E expansion, check-digit rejection) and **brand-code candidate tokens** (OCR text lines → words and adjacent-word pairs, normalized) are pure functions and get table-driven unit tests with real-world examples from each brand — they decide whether a scan finds the right paint, so they're worth the most test cases in the Existences feature.

FluentValidation validators get their own focused tests, separate from the handler — a validator test asserts *what's rejected*, a handler test asserts *what happens once it's valid*:

```csharp
// Colorly.Api.Tests/Features/Recipes/CreateRecipeValidatorTests.cs
public class CreateRecipeValidatorTests
{
    private readonly CreateRecipeValidator _validator = new();

    [Fact]
    public async Task Validate_WithRatiosNotSummingToOne_Fails()
    {
        var command = new CreateRecipeCommand("user-1", "Necron Skin", null, true,
            [new RecipeIngredientDto(1, 0.3m, 0), new RecipeIngredientDto(2, 0.3m, 1)]); // sums to 0.6

        var result = await _validator.ValidateAsync(command);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage.Contains("sum to 1.0"));
    }

    [Fact]
    public async Task Validate_WithEmptyName_Fails() =>
        Assert.False((await _validator.ValidateAsync(new CreateRecipeCommand("user-1", "", null, true, []))).IsValid);
}
```

Any handler under test that depends on "now" takes a `FakeTimeProvider` (`Microsoft.Extensions.TimeProvider.Testing`) in place of the real `TimeProvider.System` registration — see [backend-architecture.md](../architecture/backend-architecture.md#time-inject-timeprovider-never-call-datetimenowdatetimeutcnow-directly) for why handlers depend on `TimeProvider` at all rather than calling `DateTime.UtcNow` directly. This is the payoff that rule is for: a specific, controllable instant instead of "whenever the test happens to run":

```csharp
// Colorly.Api.Tests/Features/Recipes/StartRecipeConversionTests.cs (not built yet)
public class StartRecipeConversionTests
{
    [Fact]
    public async Task Handle_PublishesConversionMessage_WithTimeProviderTimestamp()
    {
        // Arrange — a fixed instant, not DateTimeOffset.UtcNow; the test's pass/fail
        // can't depend on the wall-clock moment it happens to execute.
        var fakeTime = new FakeTimeProvider(DateTimeOffset.Parse("2026-01-15T00:00:00Z"));
        var bus = new Mock<IMessageBus>();

        // Act — handlers are static, so the test calls Handle directly with its collaborators as arguments
        await StartRecipeConversionHandler.Handle(new StartRecipeConversionCommand(/* ... */), _mockDb.Object, bus.Object, fakeTime, CancellationToken.None);

        // Assert — the published message's RequestedAt is exactly the fake clock's instant,
        // not "close enough" to whatever DateTime.UtcNow returned during the test run.
        // (Wolverine also ships TestMessageContext, an IMessageBus test double that records published/sent
        // messages — evaluate in the Wolverine spike, see messaging.md.)
        bus.Verify(b => b.PublishAsync(
            It.Is<RecipeConversionMessage>(m => m.RequestedAt == fakeTime.GetUtcNow()),
            It.IsAny<DeliveryOptions?>()));
    }
}
```

`FakeTimeProvider.Advance(TimeSpan)` is the other half of this — useful for anything that reasons about elapsed time (a near-expiry check, a "was this within the last N minutes" rule), letting a test simulate minutes or days passing without an actual `Task.Delay`.

## Backend integration tests (real database, not mocked)

```csharp
// Colorly.Api.IntegrationTests/PaintApiTests.cs
[Collection("Database collection")]
public class PaintApiTests : IAsyncLifetime
{
    private MsSqlContainer _sqlContainer = new MsSqlBuilder().Build();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await _sqlContainer.StartAsync();

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.AddScoped<IDbConnection>(_ =>
                        new SqlConnection(_sqlContainer.GetConnectionString()));
                });
            });

        _client = _factory.CreateClient();
        await RunFlywayMigrationsAsync(_sqlContainer.GetConnectionString());
        await SeedTestPaintsAsync();
    }

    [Fact]
    public async Task MatchColor_WithValidRGB_Returns200()
    {
        var response = await _client.PostAsJsonAsync("/api/paints/match-color",
            new { r = 255, g = 0, b = 0 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = await response.Content.ReadFromJsonAsync<List<PaintMatchDto>>();
        Assert.NotEmpty(data);
    }

    public async Task DisposeAsync() => await _sqlContainer.DisposeAsync();
}
```

Note the explicit rule from [CLAUDE.md](../devops/dev-environment-standards.md#claudemd-files): integration tests hit a real, disposable SQL Server container via Testcontainers — never a mocked `IDbConnection` — because a mocked database can pass while the actual stored procedure (or a Flyway migration drift) is broken.

## Architectural tests (NetArchTest)

Vertical Slice/CQRS (see [../architecture/backend-architecture.md](../architecture/backend-architecture.md)) is enforced by convention, which erodes over time without something checking it. `NetArchTest.Rules` runs as ordinary xUnit `[Fact]`s against the compiled assembly, so a violation fails the build the same way a broken unit test does — no separate tool, no separate CI stage.

```csharp
// Colorly.Api.Tests/Architecture/VerticalSliceTests.cs
public class VerticalSliceTests
{
    private static readonly Assembly ApiAssembly = typeof(Program).Assembly;

    [Fact]
    public void Slices_ShouldNotReferenceEachOther()
    {
        var sliceNamespaces = new[] { "Features.Paints", "Features.Recipes", "Features.Brands", "Features.Admin" };

        foreach (var slice in sliceNamespaces)
        {
            var otherSlices = sliceNamespaces.Where(s => s != slice).ToArray();

            var result = Types.InAssembly(ApiAssembly)
                .That().ResideInNamespaceContaining(slice)
                .ShouldNot().HaveDependencyOnAny(otherSlices)
                .GetResult();

            Assert.True(result.IsSuccessful, $"{slice} depends on another slice: {string.Join(", ", result.FailingTypeNames ?? [])}");
        }
    }

    [Fact]
    public void Handlers_ShouldNotDependOnAspNetCore()
    {
        // Keeps ASP.NET Core awareness confined to the IEndpoint class in each use case's file —
        // see the CreateRecipe/MatchColor examples in docs/architecture/backend-architecture.md.
        // Wolverine handlers have no interface to key off — the convention is a class named *Handler
        // inside Features. Command/query messages carry the empty ICommand / IQuery markers.
        var result = Types.InAssembly(ApiAssembly)
            .That().ResideInNamespaceStartingWith("Colorly.Api.Features")
            .And().HaveNameEndingWith("Handler")
            .ShouldNot().HaveDependencyOn("Microsoft.AspNetCore")
            .GetResult();

        Assert.True(result.IsSuccessful);
    }

    [Fact]
    public void Endpoints_ShouldImplementIEndpoint()
    {
        // Anything named *Endpoint is expected to be auto-registered by Common/Endpoints/EndpointExtensions —
        // a class that forgets to implement IEndpoint silently never gets its route mapped
        var result = Types.InAssembly(ApiAssembly)
            .That().HaveNameEndingWith("Endpoint")
            .Should().ImplementInterface(typeof(IEndpoint))
            .GetResult();

        Assert.True(result.IsSuccessful);
    }

    [Fact]
    public void WolverineConfiguration_ShouldOnlyLiveInCommonWolverine()
    {
        // The pipeline (validation, retry policies, codegen mode) is configured once. Custom Wolverine
        // middleware classes, if ever added, live next to WolverineSetup.cs, never inside a slice.
        var result = Types.InAssembly(ApiAssembly)
            .That().HaveName("WolverineSetup").Or().HaveNameEndingWith("Middleware")
            .Should().ResideInNamespace("Colorly.Api.Common.Wolverine")
            .GetResult();

        Assert.True(result.IsSuccessful);
    }

    [Fact]
    public void Handlers_ShouldReturnResult()
    {
        // Enforces the Result-pattern convention from docs/architecture/backend-architecture.md
        // ("Error handling: the Result pattern") — expected failures are data, not exceptions.
        // Only handlers for messages that are invoked inline (ICommand / IQuery) must return Result;
        // queue-consumer handlers (messaging.md) return void/Task and are excluded by naming (*Consumer).
        var handleMethods = ApiAssembly.GetTypes()
            .Where(t => t.Name.EndsWith("Handler") && t.Namespace!.Contains("Features"))
            .Select(t => t.GetMethod("Handle") ?? t.GetMethod("HandleAsync"))
            .Where(m => m is not null);

        foreach (var method in handleMethods)
        {
            var returnType = method!.ReturnType.IsGenericType && method.ReturnType.GetGenericTypeDefinition() == typeof(Task<>)
                ? method.ReturnType.GetGenericArguments()[0]
                : method.ReturnType;
            Assert.True(
                returnType == typeof(Result) ||
                (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Result<>)),
                $"{method.DeclaringType}.{method.Name} does not return Result/Result<T>");
        }
    }
}
```

Runs alongside unit tests in CI (fast, no containers, no external dependencies — see [../devops/ci-cd-strategy.md](../devops/ci-cd-strategy.md)), not as its own pipeline stage.

## Frontend component tests (Vitest + React Testing Library)

```typescript
// __tests__/components/PaintSwatch.test.tsx
import { render, screen } from '@testing-library/react';
import { PaintSwatch } from '@/components/PaintSwatch';

describe('PaintSwatch', () => {
  it('renders paint name and brand', () => {
    const paint = { id: 1, name: 'Leadbelcher', brand: 'Citadel', hexCode: '#A8A8A8' };

    render(<PaintSwatch paint={paint} />);

    expect(screen.getByText('Leadbelcher')).toBeInTheDocument();
    expect(screen.getByText('Citadel')).toBeInTheDocument();
  });

  it('applies hex color to background', () => {
    const paint = { id: 1, name: 'Mephiston Red', brand: 'Citadel', hexCode: '#FF0000' };

    const { container } = render(<PaintSwatch paint={paint} />);

    const swatch = container.querySelector('.paint-swatch');
    expect(swatch).toHaveStyle('backgroundColor: #FF0000');
  });
});
```

## CI gating

Unit + architecture → integration → Playwright E2E run as sequential Azure Pipelines stages (not parallel) so a broken unit or architecture test fails fast before spinning up containers and a full stack for E2E — see [../devops/ci-cd-strategy.md](../devops/ci-cd-strategy.md).
