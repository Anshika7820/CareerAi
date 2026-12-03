using CareerAI.Data;
using CareerAI.Models;
using CareerAI.Services;
using CareerAI.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CareerAI.Controllers
{
    [Authorize(Roles = "Mentor")]
    public class MentorController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly NotificationService _notificationService;

        public MentorController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, NotificationService notificationService)
        {
            _db = db;
            _userManager = userManager;
            _notificationService = notificationService;
        }

        public async Task<IActionResult> Index()
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.MentorProfiles
                .FirstOrDefaultAsync(m => m.UserId == user!.Id);

            if (profile == null) return RedirectToAction("Login", "Account");

            var pendingRequests = await _db.MentorshipRequests
                .Include(r => r.StudentProfile).ThenInclude(s => s.User)
                .Include(r => r.StudentProfile).ThenInclude(s => s.TargetCareerRole)
                .Include(r => r.StudentProfile).ThenInclude(s => s.SkillGaps).ThenInclude(g => g.Skill)
                .Where(r => r.MentorProfileId == profile.Id && r.Status == "Pending")
                .OrderByDescending(r => r.RequestedAt)
                .ToListAsync();

            var activeRequests = await _db.MentorshipRequests
                .Include(r => r.StudentProfile).ThenInclude(s => s.User)
                .Where(r => r.MentorProfileId == profile.Id && r.Status == "Accepted")
                .ToListAsync();

            var upcomingSessions = await _db.MentorSessions
                .Include(s => s.MentorshipRequest).ThenInclude(r => r.StudentProfile).ThenInclude(s => s.User)
                .Where(s => s.MentorProfileId == profile.Id && s.Status == "Scheduled" && s.ScheduledAt >= DateTime.UtcNow)
                .OrderBy(s => s.ScheduledAt)
                .Take(5)
                .ToListAsync();

            var vm = new MentorDashboardViewModel
            {
                MentorProfile = profile,
                User = user!,
                PendingRequests = pendingRequests,
                ActiveRequests = activeRequests,
                UpcomingSessions = upcomingSessions,
                TotalStudents = activeRequests.Count,
                TotalSessions = profile.TotalSessions,
                PendingRequestsCount = pendingRequests.Count
            };

            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Profile()
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.MentorProfiles.FirstOrDefaultAsync(m => m.UserId == user!.Id);
            ViewBag.User = user;
            return View(profile);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Profile(MentorProfile model)
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.MentorProfiles.FirstOrDefaultAsync(m => m.UserId == user!.Id);
            if (profile == null) return NotFound();

            profile.Company = model.Company;
            profile.JobTitle = model.JobTitle;
            profile.YearsOfExperience = model.YearsOfExperience;
            profile.Bio = model.Bio;
            profile.Expertise = model.Expertise;
            profile.LinkedIn = model.LinkedIn;
            profile.IsAvailable = model.IsAvailable;
            profile.UpdatedAt = DateTime.UtcNow;

            user!.FullName = Request.Form["FullName"].ToString();
            await _userManager.UpdateAsync(user);
            await _db.SaveChangesAsync();

            TempData["Success"] = "Profile updated!";
            return RedirectToAction("Profile");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RespondRequest(int requestId, string action, string? response)
        {
            var user = await _userManager.GetUserAsync(User);
            var mentorProfile = await _db.MentorProfiles.FirstOrDefaultAsync(m => m.UserId == user!.Id);

            var request = await _db.MentorshipRequests
                .Include(r => r.StudentProfile).ThenInclude(s => s.User)
                .FirstOrDefaultAsync(r => r.Id == requestId && r.MentorProfileId == mentorProfile!.Id);

            if (request == null) return NotFound();

            request.Status = action == "accept" ? "Accepted" : "Rejected";
            request.RespondedAt = DateTime.UtcNow;
            request.MentorResponse = response;
            await _db.SaveChangesAsync();

            string studentUserId = request.StudentProfile.UserId;
            string mentorName = user?.FullName ?? "Your mentor";

            if (action == "accept")
            {
                await _notificationService.CreateAsync(studentUserId,
                    "Mentorship Request Accepted! 🎉",
                    $"{mentorName} has accepted your mentorship request.",
                    "Success", "/Mentorship/MyRequests");
            }
            else
            {
                await _notificationService.CreateAsync(studentUserId,
                    "Mentorship Request Update",
                    $"{mentorName} could not accept your request at this time.",
                    "Info", "/Mentorship/Browse");
            }

            TempData["Success"] = $"Request {request.Status.ToLower()} successfully.";
            return RedirectToAction("Index");
        }
    }

    [Authorize(Roles = "Student")]
    public class MentorshipController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly NotificationService _notificationService;

        public MentorshipController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, NotificationService notificationService)
        {
            _db = db;
            _userManager = userManager;
            _notificationService = notificationService;
        }

        [HttpGet]
        public async Task<IActionResult> Browse(string? skill, string? query)
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles
                .Include(s => s.MentorshipRequests)
                .FirstOrDefaultAsync(s => s.UserId == user!.Id);

            var mentorsQuery = _db.MentorProfiles
                .Include(m => m.User)
                .Where(m => m.IsApproved && m.IsAvailable);

            if (!string.IsNullOrEmpty(skill))
                mentorsQuery = mentorsQuery.Where(m => m.Expertise != null && m.Expertise.Contains(skill));

            if (!string.IsNullOrEmpty(query))
                mentorsQuery = mentorsQuery.Where(m => m.User.FullName.Contains(query) || (m.Bio != null && m.Bio.Contains(query)));

            var mentors = await mentorsQuery.ToListAsync();
            var skills = await _db.Skills.Select(s => s.Name).ToListAsync();

            var vm = new MentorSearchViewModel
            {
                Mentors = mentors.Select(m => new MentorCardViewModel
                {
                    Mentor = m,
                    User = m.User,
                    HasPendingRequest = profile?.MentorshipRequests.Any(r => r.MentorProfileId == m.Id && r.Status == "Pending") ?? false
                }).ToList(),
                SearchSkill = skill,
                SearchQuery = query,
                AvailableSkills = skills
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendRequest(int mentorId, string message, string areasOfHelp)
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles.FirstOrDefaultAsync(s => s.UserId == user!.Id);
            var mentor = await _db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.Id == mentorId);

            if (profile == null || mentor == null) return NotFound();

            // Check no existing pending request
            var existing = await _db.MentorshipRequests.AnyAsync(r =>
                r.StudentProfileId == profile.Id && r.MentorProfileId == mentorId && r.Status == "Pending");

            if (existing)
            {
                TempData["Error"] = "You already have a pending request with this mentor.";
                return RedirectToAction("Browse");
            }

            var request = new MentorshipRequest
            {
                StudentProfileId = profile.Id,
                MentorProfileId = mentorId,
                Message = message,
                AreasOfHelp = areasOfHelp,
                Status = "Pending",
                RequestedAt = DateTime.UtcNow
            };

            _db.MentorshipRequests.Add(request);
            await _db.SaveChangesAsync();

            await _notificationService.CreateAsync(mentor.UserId,
                "New Mentorship Request",
                $"{user?.FullName} has sent you a mentorship request.",
                "Info", "/Mentor/Index");

            TempData["Success"] = $"Request sent to {mentor.User.FullName}!";
            return RedirectToAction("MyRequests");
        }

        [HttpGet]
        public async Task<IActionResult> MyRequests()
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles.FirstOrDefaultAsync(s => s.UserId == user!.Id);

            var requests = await _db.MentorshipRequests
                .Include(r => r.MentorProfile).ThenInclude(m => m.User)
                .Include(r => r.Sessions)
                .Where(r => r.StudentProfileId == profile!.Id)
                .OrderByDescending(r => r.RequestedAt)
                .ToListAsync();

            return View(requests);
        }
    }
}
