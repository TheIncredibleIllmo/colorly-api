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
    public void Restore_lifts_a_suspension_but_never_brings_back_an_erased_account()
    {
        AddUser("admin");
        AddUser("suspended");
        AddUser("erased");
        Execute("sp_SuspendUser", new { UserId = "suspended", SuspendedBy = "admin" });
        Execute("sp_EraseUser", new { UserId = "erased" });

        string Restore(string id) => Query("sp_RestoreUser", new { UserId = id, RestoredBy = "admin" }).Single().Outcome;

        Assert.Equal(["Restored", "Erased", "NotFound", "Restored"], [Restore("suspended"), Restore("erased"), Restore("nobody"), Restore("admin")]);
        Assert.False((bool)User("suspended").IsDeleted);
        Assert.True((bool)User("erased").IsDeleted);
        Assert.Equal(1, Count("vw_ActiveUsers WHERE Id = 'suspended'"));
    }

    [Fact]
    public void Avatar_is_updated()
    {
        AddUser("user-1");
        Execute("sp_UpdateUserAvatar", new { UserId = "user-1", AvatarPath = "avatars/user-1/a" });

        Assert.Equal("avatars/user-1/a", (string)User("user-1").AvatarPath);
    }

    [Fact]
    public void The_language_is_saved_for_an_active_user_only_and_the_profile_reads_it_back()
    {
        AddUser("user-1");
        AddUser("gone");
        Execute("sp_SuspendUser", new { UserId = "gone", SuspendedBy = "user-1" });

        var saved = (int)Query("sp_SetPreferredLocale", new { UserId = "user-1", Locale = "es" }).Single().Changed;
        var skipped = (int)Query("sp_SetPreferredLocale", new { UserId = "gone", Locale = "es" }).Single().Changed;

        Assert.Equal((1, 0), (saved, skipped));
        Assert.Equal("es", (string)Query("sp_GetMe", new { UserId = "user-1" }).Single().PreferredLocale);
        Assert.Empty(Query("sp_GetMe", new { UserId = "gone" }));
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
            Execute("sp_AddToShoppingList", new { UserId = user, PaintId = paint });
            Admin.Execute("INSERT INTO Projects (UserId, Name) VALUES (@user, 'Army'); INSERT INTO ProjectSteps (ProjectId, [Order], Stage) VALUES (SCOPE_IDENTITY(), 1, 'Other')", new { user });
        }

        Execute("sp_EraseUser", new { UserId = "user-1" });

        var erased = User("user-1");
        Assert.True((bool)erased.IsDeleted);
        Assert.Equal("Deleted User", (string)erased.Username);
        Assert.Equal("erased-user-1@deleted.local", (string)erased.Email);
        Assert.NotNull(erased.ErasedAt);
        Assert.Equal(0, Count("UserFavorites WHERE UserId = 'user-1'"));
        Assert.Equal(0, Count("UserPaintInventory WHERE UserId = 'user-1'"));
        Assert.Equal(0, Count("PaintRecipes WHERE UserId = 'user-1'"));
        Assert.Equal(0, Count("ShoppingListItems WHERE UserId = 'user-1'"));
        Assert.Equal(0, Count("Projects WHERE UserId = 'user-1'"));
        Assert.Equal([1, 1, 1], [Count("ShoppingListItems"), Count("Projects"), Count("ProjectSteps")]); // user-2's
        Assert.Equal(1, Count("UserFavorites WHERE UserId = 'user-2'"));
        Assert.Equal(1, Count("UserPaintInventory WHERE UserId = 'user-2'"));
        Assert.Equal(1, Count("vw_ActiveRecipes WHERE UserId = 'user-2'"));
    }

    [Fact]
    public void Search_finds_suspended_and_erased_users_too_and_pages_newest_first()
    {
        AddUser("user-1", "one@test.invalid", "Alice");
        AddUser("user-2", "two@test.invalid", "Bob");
        AddUser("user-3", "three@test.invalid", "Carol");
        Execute("sp_SuspendUser", new { UserId = "user-2", SuspendedBy = "user-1" });
        Execute("sp_EraseUser", new { UserId = "user-3" });

        Assert.Equal(3, Query("sp_SearchUsers", new { Q = (string?)null, Skip = 0, Take = 20 }).Count);
        Assert.Equal(["user-2"], Query("sp_SearchUsers", new { Q = "bob", Skip = 0, Take = 20 }).Select(u => (string)u.Id));
        Assert.Equal(["user-1"], Query("sp_SearchUsers", new { Q = "one@test", Skip = 0, Take = 20 }).Select(u => (string)u.Id));
        Assert.Single(Query("sp_SearchUsers", new { Q = "  ", Skip = 2, Take = 20 }));
        Assert.Empty(Query("sp_SearchUsers", new { Q = "%", Skip = 0, Take = 20 })); // a wildcard is plain text
    }

    [Fact]
    public void Count_matches_what_search_finds_so_the_pages_add_up_suspended_and_erased_included()
    {
        AddUser("user-1", "one@test.invalid", "Alice");
        AddUser("user-2", "two@test.invalid", "Bob");
        AddUser("user-3", "three@test.invalid", "Carol");
        Execute("sp_SuspendUser", new { UserId = "user-2", SuspendedBy = "user-1" });
        Execute("sp_EraseUser", new { UserId = "user-3" });

        Assert.Equal(3, Admin.ExecuteScalar<int>("sp_CountUsers", new { Q = (string?)null }, commandType: System.Data.CommandType.StoredProcedure));
        Assert.Equal(1, Admin.ExecuteScalar<int>("sp_CountUsers", new { Q = "bob" }, commandType: System.Data.CommandType.StoredProcedure));
        Assert.Equal(3, Admin.ExecuteScalar<int>("sp_CountUsers", new { Q = "  " }, commandType: System.Data.CommandType.StoredProcedure));
        Assert.Equal(0, Admin.ExecuteScalar<int>("sp_CountUsers", new { Q = "%" }, commandType: System.Data.CommandType.StoredProcedure)); // a wildcard is plain text
    }

    [Fact]
    public void GetUserById_returns_the_user_even_when_suspended_and_nothing_for_an_unknown_id()
    {
        AddUser("user-1", "one@test.invalid", "Alice");
        Execute("sp_SuspendUser", new { UserId = "user-1", SuspendedBy = "user-1" });

        Assert.True((bool)Query("sp_GetUserById", new { UserId = "user-1" }).Single().IsDeleted);
        Assert.Empty(Query("sp_GetUserById", new { UserId = "nobody" }));
    }

    [Fact]
    public void Suspend_says_how_many_users_it_suspended()
    {
        AddUser("user-1");

        Assert.Equal(1, (int)Query("sp_SuspendUser", new { UserId = "user-1", SuspendedBy = "user-1" }).Single().Suspended);
        Assert.Equal(0, (int)Query("sp_SuspendUser", new { UserId = "nobody", SuspendedBy = "user-1" }).Single().Suspended);
    }
}
