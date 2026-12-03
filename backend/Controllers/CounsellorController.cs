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
    [Authorize(Roles = "Admin,Counsellor,Mentor")]
    public class CounsellorController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SkillGapService _skillGapService;
        private readonly NotificationService _notificationService;
        private readonly AuditService _auditService;

        public CounsellorController(
            ApplicationDbContext db,
            UserManager<ApplicationUser> userManager,
            SkillGapService skillGapService,
            NotificationService notificationService,
            AuditService auditService)
        {
            _db = db;
            _userManager = userManager;
            _skillGapService = skillGapService;
            _notificationService = notificationService;
            _auditService = auditService;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var students = await _db.StudentProfiles
                .Include(s => s.User)
                .Include(s => s.TargetCareerRole)
                .Include(s => s.SkillGaps).ThenInclude(g => g.Skill)
                .Include(s => s.AssessmentAttempts)
                .ToListAsync();

            // Refresh risk states
            foreach (var student in students)
            {
                await _skillGapService.UpdateStudentRiskStatusAsync(student.Id);
            }

            var studentCards = new List<StudentRiskCardViewModel>();
            double totalReadiness = 0;
            int readinessCount = 0;
            var careerCounts = new Dictionary<string, int>();

            foreach (var s in students)
            {
                int readiness = 0;
                if (s.TargetCareerRoleId.HasValue)
                {
                    readiness = await _skillGapService.GetCareerReadinessScoreAsync(s.Id, s.TargetCareerRoleId.Value);
                    totalReadiness += readiness;
                    readinessCount++;

                    string careerName = s.TargetCareerRole?.Title ?? "Unspecified";
                    careerCounts[careerName] = careerCounts.GetValueOrDefault(careerName) + 1;
                }
                else
                {
                    careerCounts["Undecided"] = careerCounts.GetValueOrDefault("Undecided") + 1;
                }

                var blockers = s.SkillGaps
                    .Where(g => g.GapCategory == "Critical")
                    .Select(g => g.Skill.Name)
                    .Take(3)
                    .ToList();

                studentCards.Add(new StudentRiskCardViewModel
                {
                    ProfileId = s.Id,
                    UserId = s.UserId,
                    StudentName = s.User?.FullName ?? "Student",
                    Email = s.User?.Email ?? string.Empty,
                    University = s.University ?? "Institution",
                    TargetCareer = s.TargetCareerRole?.Title ?? "Undecided",
                    TargetCareerId = s.TargetCareerRoleId ?? 0,
                    ReadinessScore = readiness,
                    IsAtRisk = s.IsAtRisk,
                    RiskCategory = s.RiskCategory,
                    RiskNotes = s.RiskNotes,
                    LastActiveAt = s.LastActiveAt,
                    CriticalBlockers = blockers
                });
            }

            var vm = new CounsellorDashboardViewModel
            {
                TotalStudents = students.Count,
                AtRiskStudentsCount = studentCards.Count(s => s.IsAtRisk),
                StalledStudentsCount = studentCards.Count(s => s.RiskCategory == "StalledActivity"),
                AverageReadinessScore = readinessCount > 0 ? Math.Round(totalReadiness / readinessCount, 1) : 0,
                AtRiskStudents = studentCards.Where(s => s.IsAtRisk).OrderBy(s => s.ReadinessScore).ToList(),
                AllStudents = studentCards.OrderByDescending(s => s.IsAtRisk).ThenBy(s => s.ReadinessScore).ToList(),
                CareerDistribution = careerCounts
            };

            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> StudentDetail(int id)
        {
            var student = await _db.StudentProfiles
                .Include(s => s.User)
                .Include(s => s.TargetCareerRole)
                .Include(s => s.SkillScores).ThenInclude(ss => ss.Skill)
                .Include(s => s.SkillGaps).ThenInclude(g => g.Skill)
                .Include(s => s.AssessmentAttempts).ThenInclude(a => a.Assessment)
                .FirstOrDefaultAsync(s => s.Id == id);

            if (student == null) return NotFound();

            int readiness = 0;
            if (student.TargetCareerRoleId.HasValue)
            {
                readiness = await _skillGapService.GetCareerReadinessScoreAsync(student.Id, student.TargetCareerRoleId.Value);
            }

            ViewBag.Readiness = readiness;
            return View(student);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddGuidanceNote(int studentProfileId, string note)
        {
            var student = await _db.StudentProfiles
                .Include(s => s.User)
                .FirstOrDefaultAsync(s => s.Id == studentProfileId);

            if (student == null) return NotFound();

            var currentUser = await _userManager.GetUserAsync(User);

            student.RiskNotes = $"[Counsellor Note by {currentUser?.FullName ?? "Counsellor"} on {DateTime.UtcNow:dd MMM yyyy}]: {note}";
            student.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            await _notificationService.CreateAsync(
                student.UserId,
                "New Counsellor Guidance Note 📋",
                note,
                "Info",
                "/Student/Index");

            await _auditService.LogAsync(
                currentUser?.Id,
                currentUser?.Email,
                "CounsellorGuidanceAdded",
                "Counsellor",
                null,
                $"Guidance note added for student profile #{studentProfileId}");

            TempData["Success"] = "Guidance note recorded and sent to student.";
            return RedirectToAction("StudentDetail", new { id = studentProfileId });
        }
    }
}
