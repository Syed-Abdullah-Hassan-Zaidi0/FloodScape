using System.Security.Claims;
using ClassLibraryDAL;
using ClassLibraryModel;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace FloodDestruction.Pages;

[EnableRateLimiting("login")]
public sealed class LoginModel(SiteRepository repository, IPasswordHasher<UserRecord> hasher) : PageModel
{
    [BindProperty] public string UserName { get; set; } = "";
    [BindProperty] public string Password { get; set; } = "";

    public async Task<IActionResult> OnGetAsync() => await repository.HasUsersAsync() ? Page() : RedirectToPage("/Setup");

    public async Task<IActionResult> OnPostAsync(string? returnUrl)
    {
        if (ModelState.IsValid && await repository.GetUserAsync(UserName) is { } user
            && hasher.VerifyHashedPassword(user, user.PasswordHash, Password) != PasswordVerificationResult.Failed)
        {
            var identity = new ClaimsIdentity([new(ClaimTypes.Name, user.UserName), new(ClaimTypes.Role, user.Role)],
                CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(new ClaimsPrincipal(identity));
            return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : "/admin");
        }
        ModelState.Clear();
        ModelState.AddModelError("", "The user name or password is incorrect.");
        return Page();
    }
}
