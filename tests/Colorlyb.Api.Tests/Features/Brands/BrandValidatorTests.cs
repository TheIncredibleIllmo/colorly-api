using Colorlyb.Api.Features.Brands;
using FluentValidation.TestHelper;
using SkiaSharp;

namespace Colorlyb.Api.Tests.Features.Brands;

public class BrandSlugsTests
{
    [Theory]
    [InlineData("Green Stuff World", "green-stuff-world")]
    [InlineData("  AK  ", "ak")]
    [InlineData("Pintura Ñ & Co.", "pintura-n-co")]
    [InlineData("Two  -- Thin", "two-thin")]
    [InlineData("!!!", "")]
    public void A_slug_is_made_from_the_name(string name, string slug) =>
        Assert.Equal(slug, BrandSlugs.FromName(name));

    [Theory]
    [InlineData("vallejo", true)]
    [InlineData("green-stuff-world", true)]
    [InlineData("v2", true)]
    [InlineData("", false)]
    [InlineData("-vallejo", false)]
    [InlineData("vallejo-", false)]
    [InlineData("two--thin", false)]
    [InlineData("Vallejo", false)]
    [InlineData("vallejo 2", false)]
    public void A_slug_is_lowercase_letters_digits_and_single_hyphens(string slug, bool valid) =>
        Assert.Equal(valid, BrandSlugs.IsValid(slug));

    [Fact]
    public void A_slug_has_at_most_64_characters()
    {
        Assert.True(BrandSlugs.IsValid(new string('a', 64)));
        Assert.False(BrandSlugs.IsValid(new string('a', 65)));
    }
}

public class BrandValidatorTests
{
    private static readonly CreateBrandValidator Create = new();
    private static readonly UpdateBrandValidator Update = new();

    [Fact]
    public void A_name_alone_is_enough() =>
        Create.TestValidate(new CreateBrandCommand { Name = "Two Thin Coats" }).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void The_name_is_required(string name) =>
        Create.TestValidate(new CreateBrandCommand { Name = name }).ShouldHaveValidationErrorFor(brand => brand.Name);

    [Fact]
    public void The_name_has_at_most_64_characters()
    {
        Create.TestValidate(new CreateBrandCommand { Name = new string('a', 64) }).ShouldNotHaveValidationErrorFor(brand => brand.Name);
        Create.TestValidate(new CreateBrandCommand { Name = new string('a', 65) }).ShouldHaveValidationErrorFor(brand => brand.Name);
    }

    [Fact]
    public void A_name_with_no_letters_needs_a_slug()
    {
        Create.TestValidate(new CreateBrandCommand { Name = "!!!" }).ShouldHaveValidationErrorFor("slug");
        Create.TestValidate(new CreateBrandCommand { Name = "!!!", Slug = "bang" }).ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData("https://cdn.test/logo.svg", true)]
    [InlineData("http://cdn.test/logo.svg", false)]
    [InlineData("/logo.svg", false)]
    [InlineData("logo", false)]
    public void A_logo_address_is_an_https_URL(string url, bool valid)
    {
        var result = Create.TestValidate(new CreateBrandCommand { Name = "Ok", LogoUrl = url });
        Assert.Equal(valid, result.IsValid);
    }

    [Fact]
    public void A_logo_address_has_at_most_256_characters()
    {
        var url = "https://cdn.test/" + new string('a', 256 - 17);
        Create.TestValidate(new CreateBrandCommand { Name = "Ok", LogoUrl = url }).ShouldNotHaveAnyValidationErrors();
        Create.TestValidate(new CreateBrandCommand { Name = "Ok", LogoUrl = url + "a" }).ShouldHaveValidationErrorFor(brand => brand.LogoUrl);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void An_edit_needs_the_id_from_the_route(int id, bool valid) =>
        Assert.Equal(valid, Update.TestValidate(new UpdateBrandCommand { Id = id, Name = "Ok", IsActive = true }).IsValid);
}

public class UploadBrandLogoTests
{
    private static readonly UploadBrandLogoValidator Validator = new();

    private static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(new SKColor(200, 30, 30, 128)); // half transparent
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Png, 90).ToArray();
    }

    [Fact]
    public void A_PNG_between_100_bytes_and_1_MB_is_valid() =>
        Validator.TestValidate(new UploadBrandLogoCommand(1, Png(100, 100))).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void A_file_that_is_not_an_image_is_refused() =>
        Validator.TestValidate(new UploadBrandLogoCommand(1, new byte[500])).ShouldHaveValidationErrorFor("Logo");

    [Fact]
    public void Size_limits_are_100_bytes_and_1_MB()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        Validator.TestValidate(new UploadBrandLogoCommand(1, [.. png, .. new byte[91]])).ShouldHaveValidationErrorFor("Logo");
        Validator.TestValidate(new UploadBrandLogoCommand(1, [.. png, .. new byte[92]])).ShouldNotHaveValidationErrorFor("Logo");
        Validator.TestValidate(new UploadBrandLogoCommand(1, [.. png, .. new byte[BrandLogoImages.MaxBytes - 8]])).ShouldNotHaveValidationErrorFor("Logo");
        Validator.TestValidate(new UploadBrandLogoCommand(1, [.. png, .. new byte[BrandLogoImages.MaxBytes - 7]])).ShouldHaveValidationErrorFor("Logo");
    }

    [Theory]
    [InlineData(1024, 256, 512, 128)]
    [InlineData(300, 600, 256, 512)]
    [InlineData(200, 100, 200, 100)]
    [InlineData(512, 512, 512, 512)]
    public void A_logo_fits_in_512_keeping_its_shape_and_is_never_enlarged(int width, int height, int storedWidth, int storedHeight)
    {
        var stored = BrandLogoImages.Process(Png(width, height));

        Assert.True(stored.IsSuccess);
        using var codec = SKCodec.Create(new SKMemoryStream(stored.Value!));
        Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
        Assert.Equal((storedWidth, storedHeight), (codec.Info.Width, codec.Info.Height));
    }

    [Fact]
    public void Transparency_is_kept()
    {
        using var codec = SKCodec.Create(new SKMemoryStream(BrandLogoImages.Process(Png(100, 100)).Value!));
        using var bitmap = SKBitmap.Decode(codec);
        Assert.InRange(bitmap.GetPixel(50, 50).Alpha, 100, 160);
    }

    [Theory]
    [InlineData(31, 100)]
    [InlineData(100, 31)]
    public void A_logo_smaller_than_32_pixels_on_a_side_is_refused(int width, int height) =>
        Assert.False(BrandLogoImages.Process(Png(width, height)).IsSuccess);

    [Fact]
    public void Bytes_that_are_not_an_image_are_refused() =>
        Assert.False(BrandLogoImages.Process(new byte[500]).IsSuccess);
}
