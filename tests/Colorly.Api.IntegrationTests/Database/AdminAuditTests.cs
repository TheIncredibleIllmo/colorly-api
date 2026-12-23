namespace Colorly.Api.IntegrationTests.Database;

public sealed class AdminAuditTests(DatabaseFixture database) : DatabaseTest(database)
{
    private void Record(string userId, string action = "A", short status = 200) =>
        Execute("sp_RecordAdminAction", new { UserId = userId, Action = action, Path = "/a", StatusCode = status });

    [Fact]
    public void Rows_older_than_a_year_are_dropped()
    {
        Admin.Execute("""
            INSERT INTO AdminAuditLog (OccurredAt, UserId, Action, Path, StatusCode)
            VALUES (DATEADD(DAY, -400, GETUTCDATE()), 'old', 'A', '/a', 200), (DATEADD(DAY, -300, GETUTCDATE()), 'kept', 'A', '/a', 200);
            """);

        Record("new");

        Assert.Equal(0, Count("AdminAuditLog WHERE UserId = 'old'"));
        Assert.Equal(2, Count("AdminAuditLog WHERE UserId IN ('kept', 'new')"));
    }

    [Fact]
    public void The_list_is_newest_first_paged_and_names_the_accounts_that_exist()
    {
        AddUser("alice", name: "Alice");
        Record("alice", "First");
        Record("gone", "Second", 403);
        Record("alice", "Third");

        using var results = QueryMultiple("sp_ListAdminActions", new { Skip = 1, Take = 2 });
        var rows = results.Read().ToList();

        Assert.Equal(["Second", "First"], rows.Select(row => (string)row.Action));
        Assert.Equal([null, "Alice"], rows.Select(row => (string?)row.Username));
        Assert.Equal(3, results.ReadSingle<int>());
    }
}
