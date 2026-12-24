using ClassLibraryModel;

namespace ClassLibraryDAL;

/// <summary>User accounts, articles and contact messages.</summary>
public sealed class SiteRepository(Database database)
{
    public async Task<bool> HasUsersAsync(CancellationToken ct = default) =>
        (await database.QueryAsync("SELECT TOP 1 Id FROM dbo.Users", r => r.GetInt32(0), ct)).Count > 0;

    public async Task<UserRecord?> GetUserAsync(string userName, CancellationToken ct = default) =>
        (await database.QueryAsync("SELECT Id, UserName, PasswordHash, Role FROM dbo.Users WHERE UserName=@name",
            r => new UserRecord(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3)), ct, ("@name", userName))).FirstOrDefault();

    /// <summary>Creates the administrator only while no account exists. Returns false otherwise.</summary>
    public async Task<bool> CreateFirstAdministratorAsync(string userName, string passwordHash, CancellationToken ct = default) =>
        await database.ExecuteAsync("""
            INSERT dbo.Users(UserName, PasswordHash, Role)
            SELECT @name, @hash, 'Administrator' WHERE NOT EXISTS (SELECT 1 FROM dbo.Users WITH (TABLOCKX, HOLDLOCK))
            """, ct, ("@name", userName), ("@hash", passwordHash)) == 1;

    public async Task<IReadOnlyList<ContentItem>> ListContentAsync(string? section = null, CancellationToken ct = default) =>
        await database.QueryAsync("""
            SELECT Id, Section, Heading, Info, ImageUrl, CreatedUtc FROM dbo.ContentItems
            WHERE @section IS NULL OR Section=@section ORDER BY Id DESC
            """, r => new ContentItem(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3),
                r.IsDBNull(4) ? null : r.GetString(4), r.GetDateTime(5)), ct, ("@section", section));

    public Task AddContentAsync(string section, string heading, string info, string? imageUrl, CancellationToken ct = default) =>
        database.ExecuteAsync("INSERT dbo.ContentItems(Section, Heading, Info, ImageUrl) VALUES(@section, @heading, @info, @image)", ct,
            ("@section", section), ("@heading", heading), ("@info", info), ("@image", imageUrl));

    public Task DeleteContentAsync(int id, CancellationToken ct = default) =>
        database.ExecuteAsync("DELETE dbo.ContentItems WHERE Id=@id", ct, ("@id", id));

    public Task AddMessageAsync(string name, string email, string message, CancellationToken ct = default) =>
        database.ExecuteAsync("INSERT dbo.ContactMessages(Name, Email, Message) VALUES(@name, @email, @message)", ct,
            ("@name", name), ("@email", email), ("@message", message));

    public async Task<IReadOnlyList<ContactMessage>> ListMessagesAsync(CancellationToken ct = default) =>
        await database.QueryAsync("SELECT TOP 100 Id, Name, Email, Message, CreatedUtc FROM dbo.ContactMessages ORDER BY Id DESC",
            r => new ContactMessage(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetDateTime(4)), ct);

    public Task DeleteMessageAsync(int id, CancellationToken ct = default) =>
        database.ExecuteAsync("DELETE dbo.ContactMessages WHERE Id=@id", ct, ("@id", id));
}
