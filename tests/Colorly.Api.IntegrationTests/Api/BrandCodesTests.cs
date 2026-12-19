using Colorly.Core;

namespace Colorly.Api.IntegrationTests.Api;

public class BrandCodesTests
{
    [Theory]
    [InlineData("70.951", "70951")]
    [InlineData(" 70 951 ", "70951")]
    [InlineData("70-951", "70951")]
    [InlineData("ak11001", "AK11001")]
    [InlineData("21-03", "2103")]
    public void A_typed_code_is_normalized_like_the_stored_one(string typed, string expected) =>
        Assert.Equal(expected, BrandCodes.Normalize(typed));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("...")]
    [InlineData("- -")]
    [InlineData("123456789012345678901234567890123")] // 33 characters, over the column
    public void A_code_with_nothing_to_match_is_null(string? typed) =>
        Assert.Null(BrandCodes.Normalize(typed));

    [Fact]
    public void Every_word_and_every_adjacent_pair_is_a_candidate()
    {
        var candidates = BrandCodes.Candidates(["VALLEJO", "70 951", "17 ML"]);

        Assert.Contains("VALLEJO", candidates);
        Assert.Contains("70951", candidates); // "70" + "951"
        Assert.Contains("951", candidates);
        Assert.DoesNotContain("70", candidates); // too short
        Assert.DoesNotContain("ML", candidates);
        Assert.Contains("17ML", candidates);
    }

    [Fact]
    public void Punctuation_around_a_word_is_dropped_and_inside_it_is_ignored()
    {
        var candidates = BrandCodes.Candidates(["Code: 70.951, (AK11001)"]);

        Assert.Contains("70951", candidates);
        Assert.Contains("AK11001", candidates);
        Assert.Contains("CODE", candidates);
    }

    [Fact]
    public void Candidates_are_unique_and_capped_at_the_maximum()
    {
        Assert.Equal(["ABC"], BrandCodes.Candidates(["abc ABC"]).Where(c => c == "ABC"));

        var many = Enumerable.Range(0, 500).Select(i => $"CODE{i:000}");
        Assert.Equal(300, BrandCodes.Candidates(many).Count);
    }

    [Fact]
    public void Text_that_is_not_a_code_is_still_only_candidates()
    {
        Assert.Empty(BrandCodes.Candidates([]));
        Assert.Empty(BrandCodes.Candidates(["", "  ", "- .", "a b"]));
    }
}

public class ImageInfoTests
{
    [Fact]
    public void Reads_the_size_of_a_png_and_a_jpeg()
    {
        Assert.Equal(new ImageInfo("png", 640, 480), ImageInfo.Read(TestImages.Png(640, 480)));
        Assert.Equal(new ImageInfo("jpeg", 1280, 720), ImageInfo.Read(TestImages.Jpeg(1280, 720)));
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24 })]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF })]
    public void Anything_else_or_cut_short_is_not_an_image(byte[] data) =>
        Assert.Null(ImageInfo.Read(data));

    [Fact]
    public void A_gif_is_not_accepted() =>
        Assert.Null(ImageInfo.Read("GIF89a\x01\0\x01\0"u8.ToArray()));
}
