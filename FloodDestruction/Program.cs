using System.Globalization;
using System.Threading.RateLimiting;
using ClassLibraryDAL;
using ClassLibraryModel;
using FloodDestruction;
using FloodDestruction.Services.Analysis;
using FloodDestruction.Services.Geo;
using FloodDestruction.Services.Imagery;
using FloodDestruction.Services.Reports;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("en-GB");

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;
var services = builder.Services;

services.AddRazorPages();
services.AddServerSideBlazor();
services.AddMemoryCache();
services.AddCascadingAuthenticationState();
services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/login";
    options.AccessDeniedPath = "/login";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
});
services.AddAuthorization();
services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    RateLimitPartition<string> PerAddress(HttpContext context, int permits) => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1) });
    options.AddPolicy("reports", context => PerAddress(context, 20));
    options.AddPolicy("login", context => HttpMethods.IsPost(context.Request.Method)
        ? PerAddress(context, 10) : RateLimitPartition.GetNoLimiter("read"));
});

services.AddSingleton(new Database(configuration.GetConnectionString("FloodDatabase")
    ?? throw new InvalidOperationException("The connection string FloodDatabase is missing.")));
services.AddSingleton<AnalysisRepository>();
services.AddSingleton<SiteRepository>();
services.AddSingleton<IPasswordHasher<UserRecord>, PasswordHasher<UserRecord>>();

services.Configure<AnalysisOptions>(configuration.GetSection("FloodAnalysis"));
services.AddHttpClient(nameof(PlanetaryComputerSource), client =>
{
    client.BaseAddress = new Uri(configuration["PlanetaryComputer:BaseUrl"]!);
    client.Timeout = TimeSpan.FromSeconds(100);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("Floodscape/2.0");
});
services.AddSingleton<ISatelliteImagerySource>(provider => new PlanetaryComputerSource(
    provider.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(PlanetaryComputerSource)),
    provider.GetRequiredService<ILogger<PlanetaryComputerSource>>()));
services.AddSingleton<ObservationService>();
services.AddSingleton<DistrictCatalog>();
services.AddSingleton<PopulationGrid>();
services.AddSingleton<AnalysisStorage>();
services.AddSingleton<AnalysisProcessor>();
services.AddSingleton<ReportBuilder>();
services.AddSingleton<AnalysisQueue>();
services.AddHostedService(provider => provider.GetRequiredService<AnalysisQueue>());

// Keeps sign-ins valid after a restart.
var dataProtection = services.AddDataProtection().SetApplicationName("FloodDestruction")
    .PersistKeysToFileSystem(new DirectoryInfo(new AnalysisStorage(builder.Environment, configuration).KeyFolder));
if (OperatingSystem.IsWindows()) dataProtection.ProtectKeysWithDpapi();

var app = builder.Build();

// SQL Server can need a minute or more after Windows starts, so the website waits for it.
var patience = System.Diagnostics.Stopwatch.StartNew();
while (true)
{
    try { await PrepareDatabaseAsync(); break; }
    catch (Microsoft.Data.SqlClient.SqlException ex) when (patience.Elapsed < TimeSpan.FromMinutes(4))
    {
        app.Logger.LogWarning("The database is not ready yet. Trying again in 3 seconds. ({Message})", ex.Message);
        await Task.Delay(TimeSpan.FromSeconds(3));
    }
}

if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/error");
app.Use((context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "SAMEORIGIN";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    return next();
});
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapFloodApi();
app.MapRazorPages();
app.MapBlazorHub();
app.MapFallbackToPage("/_Host");

app.Run();

async Task PrepareDatabaseAsync()
{
    await app.Services.GetRequiredService<Database>().InitialiseAsync();
    var analyses = app.Services.GetRequiredService<AnalysisRepository>();
    await analyses.FailInterruptedAsync();
    foreach (var district in app.Services.GetRequiredService<DistrictCatalog>().All)
        await analyses.SaveDistrictAsync(district.Code, district.Name, district.AreaHectares, district.BoundarySource);
}
