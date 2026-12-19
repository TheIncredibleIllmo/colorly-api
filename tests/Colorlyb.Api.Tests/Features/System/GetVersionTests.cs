using Colorlyb.Api.Features.System;

namespace Colorlyb.Api.Tests.Features.System;

public class GetVersionTests
{
    [Fact]
    public void Read_gives_the_build_the_environment_and_a_build_time()
    {
        var dto = GetVersion.Read(typeof(Program).Assembly, "Production");

        Assert.Equal("Production", dto.Environment);
        Assert.False(string.IsNullOrWhiteSpace(dto.Version));
        Assert.DoesNotContain('+', dto.Version);
        Assert.NotNull(dto.BuiltAt);
        Assert.True(dto.BuiltAt <= DateTimeOffset.UtcNow);
    }
}
