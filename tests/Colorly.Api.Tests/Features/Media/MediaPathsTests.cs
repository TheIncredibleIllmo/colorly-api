using Colorly.Api.Features.Media;

namespace Colorly.Api.Tests.Features.Media;

public class MediaPathsTests
{
    [Theory]
    [InlineData("brand-logos", "1/c3accec31fd74da0ad8760aa4de3b7f7.webp")]
    [InlineData("avatars", "user-1/abc-sm.webp")]
    public void A_public_container_and_a_plain_name_are_allowed(string container, string blob) =>
        Assert.True(MediaPaths.IsAllowed(container, blob));

    [Theory]
    [InlineData("imports", "1/file.csv")]
    [InlineData("$web", "index.html")]
    [InlineData("BRAND-LOGOS", "1/a.webp")]
    [InlineData("", "1/a.webp")]
    public void Any_other_container_is_refused(string container, string blob) =>
        Assert.False(MediaPaths.IsAllowed(container, blob));

    [Theory]
    [InlineData("")]
    [InlineData("/1/a.webp")]
    [InlineData("../imports/file.csv")]
    [InlineData("1/../../x")]
    [InlineData("1//a.webp")]
    [InlineData("./a.webp")]
    [InlineData("1\\a.webp")]
    public void A_name_that_climbs_or_is_malformed_is_refused(string blob) =>
        Assert.False(MediaPaths.IsAllowed("brand-logos", blob));

    [Fact]
    public void The_name_has_a_maximum_length()
    {
        Assert.True(MediaPaths.IsAllowed("avatars", new string('a', MediaPaths.MaxBlobLength)));
        Assert.False(MediaPaths.IsAllowed("avatars", new string('a', MediaPaths.MaxBlobLength + 1)));
    }
}
