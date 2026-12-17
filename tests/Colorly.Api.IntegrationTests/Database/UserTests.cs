namespace Colorly.Api.IntegrationTests.Database;

public class UserTests(DatabaseFixture database) : DatabaseTest(database)
{
    private dynamic User(string id) => Admin.QuerySingle("SELECT * FROM Users WHERE Id = @id", new { id });

    [Fact]
    public void Upsert_updates_email_but_keeps_username()
    {
        AddUser("user-1", "old@test.invalid", "Test Painter");
        AddUser("user-1", "new@test.invalid", "Ignored");

        var user = User("user-1");
        Assert.Equal("new@test.invalid", (string)user.Email);
        Assert.Equal("Test Painter", (string)user.Username);
    }

    [Fact]
    public void Upsert_without_email_claim_keeps_stored_email()
    {
        AddUser("user-1", "one@test.invalid");
        AddUser("user-1", email: null);

        Assert.Equal("one@test.invalid", (string)User("user-1").Email);
    }

    [Theory]
    [InlineData("someone@test.invalid")]
    [InlineData("   ")]
    public void Upsert_never_uses_an_email_or_blank_as_username(string displayName)
    {
        AddUser("abcdefgh-123", name: displayName);

        Assert.Equal("painter-abcdefgh", (string)User("abcdefgh-123").Username);
    }

    private bool IsBlocked(string id, string? email = null) =>
        (bool)Query("sp_UpsertUser", new { UserId = id, Email = email, DisplayName = id }).Single().IsBlocked;

    [Fact]
    public void Suspended_and_erased_users_are_reported_as_blocked()
    {
        Assert.False(IsBlocked("suspended"));
        Assert.False(IsBlocked("erased"));
        AddUser("admin");

        Execute("sp_SuspendUser", new { UserId = "suspended", SuspendedBy = "admin" });
        Execute("sp_EraseUser", new { UserId = "erased" });

        Assert.True(IsBlocked("suspended"));
        Assert.True(IsBlocked("erased", "back@test.invalid"));
        Assert.Equal("erased-erased@deleted.local", (string)User("erased").Email);
    }

    [Fact]
    public void Avatar_is_updated()
    {
        AddUser("user-1");
        Execute("sp_UpdateUserAvatar", new { UserId = "user-1", AvatarPath = "avatars/user-1/a" });

        Assert.Equal("avatars/user-1/a", (string)User("user-1").AvatarPath);
    }

    [Fact]
    public void Suspend_hides_the_user_and_records_who_did_it()
    {
        AddUser("user-1");
        AddUser("admin");
        Execute("sp_SuspendUser", new { UserId = "user-1", SuspendedBy = "admin" });

        Assert.Equal(0, Count("vw_ActiveUsers WHERE Id = 'user-1'"));
        Assert.Equal("admin", (string)User("user-1").UpdatedBy);
    }

    [Fact]
    public void Erase_removes_personal_data_and_only_that_users_data()
    {
        AddUser("user-1", "one@test.invalid", "Real Name");
        AddUser("user-2", "two@test.invalid");
        var paint = UpsertPaint(BrandId("vallejo"), "Red", (200, 20, 20));
        foreach (var user in new[] { "user-1", "user-2" })
        {
            Execute("sp_AddFavoritePaint", new { UserId = user, PaintId = paint });
            Execute("sp_AddToInventory", new { UserId = user, PaintId = paint });
            Admin.Execute("INSERT INTO PaintRecipes (UserId, Name) VALUES (@user, 'Mix')", new { user });
        }

        Execute("sp_EraseUser", new { UserId = "user-1" });

        var erased = User("user-1");
        Assert.True((bool)erased.IsDeleted);
        Assert.Equal("Deleted User", (string)erased.Username);
        Assert.Equal("erased-user-1@deleted.local", (string)erased.Email);
        Assert.Equal(0, Count("UserFavorites WHERE UserId = 'user-1'"));
        Assert.Equal(0, Count("UserPaintInventory WHERE UserId = 'user-1'"));
        Assert.Equal(0, Count("vw_ActiveRecipes WHERE UserId = 'user-1'"));
        Assert.Equal(1, Count("UserFavorites WHERE UserId = 'user-2'"));
        Assert.Equal(1, Count("UserPaintInventory WHERE UserId = 'user-2'"));
        Assert.Equal(1, Count("vw_ActiveRecipes WHERE UserId = 'user-2'"));
    }
}
