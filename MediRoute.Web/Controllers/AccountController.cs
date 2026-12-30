using System.Security.Claims;
using System.Text.RegularExpressions;
using MediRoute.Services;
using MediRoute.Services.Data;
using MediRoute.Web.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace MediRoute.Web.Controllers;

public class AccountController(MediRouteDbContext db, IPasswordHasher<User> hasher, IAuditService audit) : Controller
{
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        return View(new LoginViewModel());
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        if (!ModelState.IsValid) return View(model);

        var loginId = model.Phone.Trim();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Phone == loginId);
        var now = DateTime.UtcNow;

        // Account lockout: too many wrong passwords in a row blocks the account for a few minutes.
        if (user?.LockedUntil is DateTime until && until > now)
        {
            var minutes = (int)Math.Ceiling((until - now).TotalMinutes);
            ModelState.AddModelError("", $"Too many failed attempts. Try again in {minutes} minute(s).");
            return View(model);
        }

        var valid = user is not null && user.IsActive &&
                    hasher.VerifyHashedPassword(user, user.PasswordHash, model.Password) != PasswordVerificationResult.Failed;
        if (!valid || user is null)
        {
            if (user is not null)
            {
                user.FailedLoginCount++;
                if (user.FailedLoginCount >= Rules.MaxFailedLogins)
                {
                    user.LockedUntil = now + Rules.LockoutDuration;
                    user.FailedLoginCount = 0;
                }
                await db.SaveChangesAsync();
            }
            await audit.LogAsync(loginId, "Login failed", "Account");
            // The same message for every failure, so nobody can discover which accounts exist.
            ModelState.AddModelError("", "Invalid phone number, username or password.");
            return View(model);
        }

        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        await db.SaveChangesAsync();
        await audit.LogAsync(user.Phone, "Login", "Account");

        await SignInUserAsync(user);
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl);
        return RedirectToHome(user.Role);
    }

    // AUTH-03: customer self-registration (always a Customer account).
    [HttpGet]
    public IActionResult Register() => View(new RegisterViewModel());

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("login")]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var phone = model.Phone.Trim();
        if (await db.Users.AnyAsync(u => u.Phone == phone))
        {
            ModelState.AddModelError(nameof(model.Phone), "This mobile number is already registered. Try logging in.");
            return View(model);
        }

        var user = new User
        {
            Name = Regex.Replace(model.Name.Trim(), @"\s+", " "),
            Phone = phone,
            Role = Roles.Customer,
            IsActive = true
        };
        user.PasswordHash = hasher.HashPassword(user, model.Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        await audit.LogAsync(phone, "Registered", "Customer account");

        await SignInUserAsync(user);
        return RedirectToHome(user.Role);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Index", "Home");
    }

    public IActionResult Denied() => View();

    private async Task SignInUserAsync(User user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Name),
            new(ClaimTypes.Role, user.Role)
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    }

    private IActionResult RedirectToHome(string role) => role switch
    {
        Roles.Admin => RedirectToAction("Index", "Admin"),
        Roles.Dispatcher => RedirectToAction("Index", "Dispatcher"),
        Roles.Rider => RedirectToAction("Index", "Rider"),
        Roles.Customer => RedirectToAction("Index", "Customer"),
        _ => RedirectToAction("Index", "Home")
    };
}
