using System.ComponentModel.DataAnnotations;
using System.Net;
using ClassLibraryDAL;
using ClassLibraryModel;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FloodDestruction.Pages;

/// <summary>Creates the first account, so that the application never ships with a known password.</summary>
public sealed class SetupModel(SiteRepository repository, IPasswordHasher<UserRecord> hasher) : PageModel
{
    [BindProperty, StringLength(60, MinimumLength = 3)] public string UserName { get; set; } = "";
    [BindProperty, StringLength(200, MinimumLength = 10)] public string Password { get; set; } = "";
    [BindProperty, Compare(nameof(Password), ErrorMessage = "The passwords do not match.")] public string Repeat { get; set; } = "";

    private bool IsLocal => HttpContext.Connection.RemoteIpAddress is { } address && IPAddress.IsLoopback(address);

    public async Task<IActionResult> OnGetAsync() =>
        !IsLocal ? NotFound() : await repository.HasUsersAsync() ? RedirectToPage("/Login") : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        if (!IsLocal) return NotFound();
        if (!ModelState.IsValid) return Page();
        var hash = hasher.HashPassword(new UserRecord(0, UserName, "", ""), Password);
        await repository.CreateFirstAdministratorAsync(UserName.Trim(), hash);
        return RedirectToPage("/Login");
    }
}
