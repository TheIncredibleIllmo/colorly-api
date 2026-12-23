-- Who changed what as an Admin. One row per request that is not a read; never its body or query string (personal data).
-- No foreign key to Users: a record outlives the account it names.
CREATE TABLE [dbo].[AdminAuditLog] (
    [Id] BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_AdminAuditLog] PRIMARY KEY CLUSTERED,
    [OccurredAt] DATETIME2 NOT NULL CONSTRAINT [DF_AdminAuditLog_OccurredAt] DEFAULT GETUTCDATE(),
    [UserId] NVARCHAR(450) NOT NULL,
    [Action] NVARCHAR(128) NOT NULL,     -- the route's name, such as AssignRole
    [Path] NVARCHAR(256) NOT NULL,       -- the address, which holds the id of what was changed
    [StatusCode] SMALLINT NOT NULL       -- the HTTP answer: 2xx done, 4xx refused, 500 failed
);
GO
CREATE INDEX [IX_AdminAuditLog_OccurredAt] ON [dbo].[AdminAuditLog] ([OccurredAt]);
