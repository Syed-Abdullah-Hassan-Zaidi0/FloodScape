namespace ClassLibraryModel;

public sealed record UserRecord(int Id, string UserName, string PasswordHash, string Role);

/// <summary>Page sections that an administrator can add articles to.</summary>
public static class ContentSection
{
    public const string FloodInformation = "FloodInformation";
    public const string Pakistan = "Pakistan";
    public const string Larkana = "Larkana";
    public const string Sukkur = "Sukkur";
    public const string Shikarpur = "Shikarpur";

    public static readonly IReadOnlyList<string> All = [FloodInformation, Pakistan, Larkana, Sukkur, Shikarpur];
}

public sealed record ContentItem(int Id, string Section, string Heading, string Info, string? ImageUrl, DateTime CreatedUtc);

public sealed record ContactMessage(int Id, string Name, string Email, string Message, DateTime CreatedUtc);

public sealed record ReportRecord(int Id, Guid AnalysisId, string FileName, int SizeBytes, DateTime CreatedUtc);
