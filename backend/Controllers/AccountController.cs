using CareerAI.Data;
using CareerAI.Models;
using CareerAI.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CareerAI.Controllers
{
    public class AccountController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly ApplicationDbContext _db;
        private readonly Services.AuditService _auditService;

        public AccountController(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            RoleManager<IdentityRole> roleManager,
            ApplicationDbContext db,
            Services.AuditService auditService)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _roleManager = roleManager;
            _db = db;
            _auditService = auditService;
        }

        [HttpGet]
        public IActionResult Register() => User.Identity?.IsAuthenticated == true ? RedirectToRoleDashboard() : View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            var user = new ApplicationUser
            {
                FullName = model.FullName,
                UserName = model.Email,
                Email = model.Email,
                CreatedAt = DateTime.UtcNow
            };

            var result = await _userManager.CreateAsync(user, model.Password);
            if (!result.Succeeded)
            {
                foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
                return View(model);
            }

            // Ensure roles exist
            await EnsureRolesAsync();

            string role = model.Role == "Mentor" ? "Mentor" : "Student";
            await _userManager.AddToRoleAsync(user, role);

            // Create profile
            if (role == "Student")
            {
                var profile = new StudentProfile
                {
                    UserId = user.Id,
                    University = model.University,
                    GraduationYear = model.GraduationYear,
                    LastActiveAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                _db.StudentProfiles.Add(profile);
            }
            else
            {
                var profile = new MentorProfile
                {
                    UserId = user.Id,
                    JobTitle = model.JobTitle,
                    YearsOfExperience = model.YearsOfExperience ?? 0,
                    IsApproved = false,
                    UpdatedAt = DateTime.UtcNow
                };
                _db.MentorProfiles.Add(profile);
            }

            await _db.SaveChangesAsync();

            await _auditService.LogAsync(
                user.Id,
                user.Email,
                "UserRegistered",
                "Security",
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                $"New user registered as {role}");

            await _signInManager.SignInAsync(user, isPersistent: false);

            TempData["Welcome"] = $"Welcome to CareerAI, {user.FullName}! 🎉";
            return RedirectToRoleDashboard();
        }

        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true) return RedirectToRoleDashboard();
            ViewData["ReturnUrl"] = returnUrl;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
        {
            if (!ModelState.IsValid) return View(model);

            var result = await _signInManager.PasswordSignInAsync(model.Email, model.Password, model.RememberMe, lockoutOnFailure: false);

            var ip = HttpContext.Connection.RemoteIpAddress?.ToString();

            if (result.Succeeded)
            {
                var user = await _userManager.FindByEmailAsync(model.Email);
                await _auditService.LogAsync(
                    user?.Id,
                    model.Email,
                    "LoginSuccess",
                    "Security",
                    ip,
                    "User signed in successfully");

                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                    return Redirect(returnUrl);
                return RedirectToRoleDashboard();
            }

            await _auditService.LogAsync(
                null,
                model.Email,
                "LoginFailed",
                "Security",
                ip,
                "Failed password authentication attempt",
                isSuccess: false);

            ModelState.AddModelError("", "Invalid email or password.");
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            var user = await _userManager.GetUserAsync(User);
            await _auditService.LogAsync(
                user?.Id,
                user?.Email,
                "UserLogout",
                "Security",
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                "User logged out");

            await _signInManager.SignOutAsync();
            return RedirectToAction("Index", "Home");
        }

        private IActionResult RedirectToRoleDashboard()
        {
            if (User.IsInRole("Admin")) return RedirectToAction("Index", "Admin");
            if (User.IsInRole("Counsellor")) return RedirectToAction("Index", "Counsellor");
            if (User.IsInRole("Mentor")) return RedirectToAction("Index", "Mentor");
            return RedirectToAction("Index", "Student");
        }

        private async Task EnsureRolesAsync()
        {
            string[] roles = ["Student", "Mentor", "Admin", "Counsellor"];
            foreach (var role in roles)
                if (!await _roleManager.RoleExistsAsync(role))
                    await _roleManager.CreateAsync(new IdentityRole(role));
        }
    }
}
