-- Runs at every start. Every statement must be safe to repeat. Batches are separated by GO.
IF OBJECT_ID('dbo.Users') IS NULL
CREATE TABLE dbo.Users(
    Id INT IDENTITY PRIMARY KEY,
    UserName NVARCHAR(60) NOT NULL UNIQUE,
    PasswordHash NVARCHAR(400) NOT NULL,
    Role NVARCHAR(30) NOT NULL,
    CreatedUtc DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME());
GO
IF OBJECT_ID('dbo.Districts') IS NULL
CREATE TABLE dbo.Districts(
    Code VARCHAR(20) PRIMARY KEY,
    Name NVARCHAR(60) NOT NULL,
    AreaHa FLOAT NOT NULL,
    BoundarySource NVARCHAR(200) NOT NULL);
GO
IF OBJECT_ID('dbo.Analyses') IS NULL
CREATE TABLE dbo.Analyses(
    Id UNIQUEIDENTIFIER PRIMARY KEY,
    ParametersHash CHAR(64) NOT NULL,
    DistrictCode VARCHAR(20) NOT NULL REFERENCES dbo.Districts(Code),
    PreStart DATE NOT NULL, PreEnd DATE NOT NULL, PostStart DATE NOT NULL, PostEnd DATE NOT NULL,
    Polarization CHAR(2) NOT NULL,
    ChangeThresholdDb FLOAT NOT NULL, WaterThresholdDb FLOAT NOT NULL,
    MaxSlopeDegrees FLOAT NOT NULL, MinClusterPixels INT NOT NULL,
    Status VARCHAR(12) NOT NULL, Progress INT NOT NULL DEFAULT 0,
    StageMessage NVARCHAR(300) NULL, ErrorMessage NVARCHAR(1000) NULL,
    RequestedUtc DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(), CompletedUtc DATETIME2 NULL,
    DistrictAreaHa FLOAT NULL, FloodAreaHa FLOAT NULL, PermanentWaterHa FLOAT NULL,
    CoveragePercent FLOAT NULL, PixelSizeMetres FLOAT NULL,
    West FLOAT NULL, South FLOAT NULL, East FLOAT NULL, North FLOAT NULL);
GO
IF INDEXPROPERTY(OBJECT_ID('dbo.Analyses'), 'IX_Analyses_District', 'IndexID') IS NULL
CREATE INDEX IX_Analyses_District ON dbo.Analyses(DistrictCode, RequestedUtc DESC);
GO
IF INDEXPROPERTY(OBJECT_ID('dbo.Analyses'), 'IX_Analyses_Hash', 'IndexID') IS NULL
CREATE INDEX IX_Analyses_Hash ON dbo.Analyses(ParametersHash, Status);
GO
IF OBJECT_ID('dbo.AnalysisScenes') IS NULL
CREATE TABLE dbo.AnalysisScenes(
    Id INT IDENTITY PRIMARY KEY,
    AnalysisId UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.Analyses(Id) ON DELETE CASCADE,
    Period VARCHAR(4) NOT NULL, ItemId VARCHAR(120) NOT NULL, Platform VARCHAR(30) NOT NULL,
    AcquiredUtc DATETIME2 NOT NULL, OrbitState VARCHAR(12) NOT NULL, RelativeOrbit INT NOT NULL,
    Polarizations VARCHAR(20) NOT NULL, InstrumentMode VARCHAR(10) NOT NULL,
    INDEX IX_AnalysisScenes_Analysis(AnalysisId));
GO
IF OBJECT_ID('dbo.ExposureResults') IS NULL
CREATE TABLE dbo.ExposureResults(
    Id INT IDENTITY PRIMARY KEY,
    AnalysisId UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.Analyses(Id) ON DELETE CASCADE,
    Category VARCHAR(20) NOT NULL, ExposedValue FLOAT NOT NULL, TotalValue FLOAT NOT NULL,
    Unit NVARCHAR(20) NOT NULL, Dataset NVARCHAR(200) NOT NULL, DatasetDate NVARCHAR(30) NOT NULL,
    INDEX IX_ExposureResults_Analysis(AnalysisId));
GO
IF OBJECT_ID('dbo.Reports') IS NULL
CREATE TABLE dbo.Reports(
    Id INT IDENTITY PRIMARY KEY,
    AnalysisId UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.Analyses(Id) ON DELETE CASCADE,
    FileName NVARCHAR(200) NOT NULL, SizeBytes INT NOT NULL,
    CreatedUtc DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME());
GO
IF OBJECT_ID('dbo.ContactMessages') IS NULL
CREATE TABLE dbo.ContactMessages(
    Id INT IDENTITY PRIMARY KEY,
    Name NVARCHAR(100) NOT NULL, Email NVARCHAR(200) NOT NULL, Message NVARCHAR(2000) NOT NULL,
    CreatedUtc DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME());
GO
-- Articles used to live in five identical tables. Rows are copied once; the old tables are left alone.
IF OBJECT_ID('dbo.ContentItems') IS NULL
BEGIN
    CREATE TABLE dbo.ContentItems(
        Id INT IDENTITY PRIMARY KEY,
        Section VARCHAR(30) NOT NULL, Heading NVARCHAR(200) NOT NULL, Info NVARCHAR(MAX) NOT NULL,
        ImageUrl NVARCHAR(500) NULL, CreatedUtc DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
        INDEX IX_ContentItems_Section(Section));
    DECLARE @old TABLE(TableName sysname, ImageColumn sysname, Section VARCHAR(30));
    INSERT @old VALUES ('HomeFloodInfo','imageURL','FloodInformation'), ('PakFloodInfo','imageURL6','Pakistan'),
        ('Larkana','imageURL3','Larkana'), ('Sukkur','imageURL4','Sukkur'), ('Shikarpur','imageURL5','Shikarpur');
    DECLARE @sql NVARCHAR(MAX) = N'';
    SELECT @sql += N'INSERT dbo.ContentItems(Section, Heading, Info, ImageUrl) SELECT ''' + Section
        + N''', ISNULL(heading, ''''), ISNULL(info, ''''), ' + QUOTENAME(ImageColumn) + N' FROM dbo.' + QUOTENAME(TableName) + N';'
    FROM @old WHERE COL_LENGTH('dbo.' + TableName, ImageColumn) IS NOT NULL;
    EXEC sp_executesql @sql;
END
