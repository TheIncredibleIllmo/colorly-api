using Colorlyb.Api.Common.Avatars;
using Colorlyb.Api.Features.Users;
using FluentValidation.TestHelper;

namespace Colorlyb.Api.Tests.Features.Users;

public class UploadProfilePhotoValidatorTests
{
    private static readonly UploadProfilePhotoValidator Validator = new();

    private static byte[] Png(int length)
    {
        var data = new byte[length];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(data, 0);
        return data;
    }

    [Theory]
    [InlineData(AvatarImages.MinBytes, true)]
    [InlineData(AvatarImages.MaxBytes, true)]
    [InlineData(AvatarImages.MinBytes - 1, false)]
    [InlineData(AvatarImages.MaxBytes + 1, false)]
    [InlineData(0 + 20, false)]
    public void The_photo_is_between_1_KB_and_5_MB(int length, bool valid) =>
        Assert.Equal(valid, Validator.TestValidate(new UploadProfilePhotoCommand("user", Png(length))).IsValid);

    [Fact]
    public void The_photo_must_be_a_JPEG_PNG_or_WebP()
    {
        var gif = new byte[2000];
        "GIF89a"u8.CopyTo(gif);

        Assert.False(Validator.TestValidate(new UploadProfilePhotoCommand("user", gif)).IsValid);
    }

    [Fact]
    public void The_photo_is_never_written_to_a_log() =>
        Assert.Equal(nameof(UploadProfilePhotoCommand), new UploadProfilePhotoCommand("user", Png(2000)).ToString());
}
