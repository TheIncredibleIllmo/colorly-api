---
trigger: glob
globs: **/tests/**/*.cs
---

# Tests

Design: `docs/testing/testing-strategy.md`. xUnit v3 on Microsoft.Testing.Platform.

- **`tests/Colorly.Api.Tests`** holds unit tests: validators, `Colorly.Core` helpers (`Gtin`, `HexColor`, `BrandCodes`, `VallejoBarcodes`, `MonumentBarcodes`, `AkBarcodes`, `GreenStuffWorldBarcodes`, `AmmoBarcodes`, `PainterWheel`, `ImageInfo`, `PaintFields`) and any other pure logic. No Docker, no network. Mirror `Colorly.Api/Features/` by path: `Features/Paints/MatchColor.cs` is tested in `Features/Paints/`. Core helpers are tested in `Core/`.
- **`tests/Colorly.Api.IntegrationTests`** runs against a real SQL Server in Testcontainers. Do not mock the database; do not substitute SQLite or in-memory providers. Needs Docker.
- Validators are tested with `FluentValidation.TestHelper` (`TestValidate`, `ShouldHaveValidationErrorFor`). Test both sides of every boundary (0, 1, max, max + 1).
- Time comes from a fake `TimeProvider`; no `Task.Delay` and no real clock in a test.
- Name a test for what it asserts (`A_ratio_has_at_most_two_decimals`), one behaviour each. Use `[Theory]` with `[InlineData]` for tables of cases.
- Run `./scripts/test.sh`, or `dotnet test --project tests/Colorly.Api.Tests` for the fast unit tests alone.
