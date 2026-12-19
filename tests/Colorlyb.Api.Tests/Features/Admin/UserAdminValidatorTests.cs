using Colorlyb.Api.Features.Admin;
using FluentValidation.TestHelper;

namespace Colorlyb.Api.Tests.Features.Admin;

public class SearchUsersValidatorTests
{
    private static readonly SearchUsersValidator Validator = new();

    [Theory]
    [InlineData(0, 20, true)]
    [InlineData(-1, 20, false)]
    [InlineData(0, 0, false)]
    [InlineData(0, 100, true)]
    [InlineData(0, 101, false)]
    public void Skip_and_take_are_bounded(int skip, int take, bool valid) =>
        Assert.Equal(valid, Validator.TestValidate(new SearchUsersQuery(null, skip, take)).IsValid);

    [Fact]
    public void The_search_text_has_at_most_100_characters()
    {
        Validator.TestValidate(new SearchUsersQuery(new string('a', 100), 0, 20)).ShouldNotHaveValidationErrorFor(q => q.Q);
        Validator.TestValidate(new SearchUsersQuery(new string('a', 101), 0, 20)).ShouldHaveValidationErrorFor(q => q.Q);
    }

    [Fact]
    public void The_search_text_is_never_written_to_a_log() =>
        Assert.Equal(nameof(SearchUsersQuery), new SearchUsersQuery("someone@example.com", 0, 20).ToString());
}

public class AssignRoleValidatorTests
{
    private static readonly AssignRoleValidator Validator = new();

    [Theory]
    [InlineData("Admin", true)]
    [InlineData("admin", true)]
    [InlineData(" Painter ", true)]
    [InlineData("Owner", false)]
    [InlineData("", false)]
    public void The_role_is_Painter_or_Admin(string role, bool valid) =>
        Assert.Equal(valid, Validator.TestValidate(new AssignRoleCommand("user", role, "admin")).IsValid);
}
