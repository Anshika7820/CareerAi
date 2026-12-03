using CareerAI.Data;
using CareerAI.Models;
using CareerAI.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CareerAI.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;

        public AdminController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager)
        {
            _db = db;
            _userManager = userManager;
            _roleManager = roleManager;
        }

        public async Task<IActionResult> Index()
        {
            var totalStudents = await _db.StudentProfiles.CountAsync();
            var totalMentors = await _db.MentorProfiles.CountAsync();
            var totalAssessments = await _db.AssessmentAttempts.CountAsync(a => a.IsCompleted);
            var totalRequests = await _db.MentorshipRequests.CountAsync();
            var pendingApprovals = await _db.MentorProfiles.CountAsync(m => !m.IsApproved);

            // Students by career
            var studentsByCareer = await _db.StudentProfiles
                .Where(s => s.TargetCareerRole != null)
                .GroupBy(s => s.TargetCareerRole!.Title)
                .Select(g => new { Career = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Career, x => x.Count);

            // Top skill gaps
            var topSkillGaps = await _db.SkillGaps
                .Include(g => g.Skill)
                .Where(g => g.GapSize > 0)
                .GroupBy(g => g.Skill.Name)
                .Select(g => new { Skill = g.Key, Count = g.Count() })
                .OrderByDescending(g => g.Count)
                .Take(5)
                .ToDictionaryAsync(x => x.Skill, x => x.Count);

            var recentUsers = await _userManager.Users
                .OrderByDescending(u => u.CreatedAt)
                .Take(10)
                .ToListAsync();

            var vm = new AdminDashboardViewModel
            {
                TotalStudents = totalStudents,
                TotalMentors = totalMentors,
                TotalAssessments = totalAssessments,
                TotalMentorshipRequests = totalRequests,
                PendingMentorApprovals = pendingApprovals,
                StudentsByCareer = studentsByCareer,
                TopSkillGaps = topSkillGaps,
                RecentUsers = recentUsers
            };

            return View(vm);
        }

        // ====================== CAREER ROLES ======================
        public async Task<IActionResult> Careers() => View(await _db.CareerRoles.Include(c => c.SkillRequirements).ThenInclude(r => r.Skill).ToListAsync());

        [HttpGet] public IActionResult CreateCareer() => View(new CareerRole());

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateCareer(CareerRole model)
        {
            if (!ModelState.IsValid) return View(model);
            _db.CareerRoles.Add(model);
            await _db.SaveChangesAsync();
            TempData["Success"] = "Career role created!";
            return RedirectToAction("Careers");
        }

        [HttpGet]
        public async Task<IActionResult> EditCareer(int id) => View(await _db.CareerRoles.FindAsync(id));

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> EditCareer(CareerRole model)
        {
            if (!ModelState.IsValid) return View(model);
            _db.CareerRoles.Update(model);
            await _db.SaveChangesAsync();
            TempData["Success"] = "Career role updated!";
            return RedirectToAction("Careers");
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteCareer(int id)
        {
            var career = await _db.CareerRoles.FindAsync(id);
            if (career != null) { _db.CareerRoles.Remove(career); await _db.SaveChangesAsync(); }
            TempData["Success"] = "Career role deleted.";
            return RedirectToAction("Careers");
        }

        // ====================== SKILLS ======================
        public async Task<IActionResult> Skills() => View(await _db.Skills.ToListAsync());

        [HttpGet] public IActionResult CreateSkill() => View(new Skill());

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateSkill(Skill model)
        {
            if (!ModelState.IsValid) return View(model);
            _db.Skills.Add(model);
            await _db.SaveChangesAsync();
            TempData["Success"] = "Skill created!";
            return RedirectToAction("Skills");
        }

        [HttpGet] public async Task<IActionResult> EditSkill(int id) => View(await _db.Skills.FindAsync(id));

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> EditSkill(Skill model)
        {
            if (!ModelState.IsValid) return View(model);
            _db.Skills.Update(model);
            await _db.SaveChangesAsync();
            TempData["Success"] = "Skill updated!";
            return RedirectToAction("Skills");
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteSkill(int id)
        {
            var skill = await _db.Skills.FindAsync(id);
            if (skill != null)
            {
                _db.Skills.Remove(skill);
                await _db.SaveChangesAsync();
                TempData["Success"] = "Skill deleted.";
            }
            return RedirectToAction("Skills");
        }

        // ====================== ASSESSMENTS ======================
        public async Task<IActionResult> Assessments() => View(await _db.Assessments.Include(a => a.CareerRole).Include(a => a.Questions).ToListAsync());

        [HttpGet] public async Task<IActionResult> CreateAssessment() { ViewBag.Careers = await _db.CareerRoles.ToListAsync(); return View(new Assessment()); }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateAssessment(Assessment model)
        {
            if (!ModelState.IsValid) { ViewBag.Careers = await _db.CareerRoles.ToListAsync(); return View(model); }
            _db.Assessments.Add(model);
            await _db.SaveChangesAsync();
            TempData["Success"] = "Assessment created!";
            return RedirectToAction("Assessments");
        }

        [HttpGet]
        public async Task<IActionResult> ManageQuestions(int id)
        {
            var assessment = await _db.Assessments
                .Include(a => a.CareerRole)
                .Include(a => a.Questions)
                    .ThenInclude(q => q.Options)
                .Include(a => a.Questions)
                    .ThenInclude(q => q.TestCases)
                .Include(a => a.Questions)
                    .ThenInclude(q => q.Skill)
                .FirstOrDefaultAsync(a => a.Id == id);

            if (assessment == null) return NotFound();
            ViewBag.Skills = await _db.Skills.ToListAsync();
            return View(assessment);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateQuestion(
            int assessmentId,
            int? skillId,
            string questionText,
            string questionType,
            string? codeSnippet,
            string? expectedOutput,
            string difficulty,
            int points,
            string[]? options,
            int correctOptionIndex)
        {
            var assessment = await _db.Assessments.FindAsync(assessmentId);
            if (assessment == null) return NotFound();

            int nextOrder = (await _db.Questions.Where(q => q.AssessmentId == assessmentId).CountAsync()) + 1;

            var q = new Question
            {
                AssessmentId = assessmentId,
                SkillId = skillId,
                QuestionText = questionText,
                QuestionType = questionType ?? "MCQ",
                CodeSnippet = codeSnippet,
                ExpectedOutput = expectedOutput,
                Difficulty = difficulty ?? "Medium",
                Points = points > 0 ? points : 1,
                OrderIndex = nextOrder
            };

            _db.Questions.Add(q);
            await _db.SaveChangesAsync();

            if (questionType == "MCQ" && options != null && options.Length > 0)
            {
                for (int i = 0; i < options.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(options[i]))
                    {
                        _db.QuestionOptions.Add(new QuestionOption
                        {
                            QuestionId = q.Id,
                            OptionText = options[i].Trim(),
                            IsCorrect = (i == correctOptionIndex),
                            OrderIndex = i + 1
                        });
                    }
                }
                await _db.SaveChangesAsync();
            }

            TempData["Success"] = "Question added to assessment!";
            return RedirectToAction("ManageQuestions", new { id = assessmentId });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteQuestion(int id, int assessmentId)
        {
            var question = await _db.Questions.FindAsync(id);
            if (question != null)
            {
                _db.Questions.Remove(question);
                await _db.SaveChangesAsync();
                TempData["Success"] = "Question deleted.";
            }
            return RedirectToAction("ManageQuestions", new { id = assessmentId });
        }

        // ====================== RESOURCES ======================
        public async Task<IActionResult> Resources() => View(await _db.LearningResources.Include(r => r.SkillMappings).ThenInclude(m => m.Skill).ToListAsync());

        [HttpGet] public async Task<IActionResult> CreateResource() { ViewBag.Skills = await _db.Skills.ToListAsync(); return View(new LearningResource()); }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateResource(LearningResource model, int[] skillIds)
        {
            if (!ModelState.IsValid) { ViewBag.Skills = await _db.Skills.ToListAsync(); return View(model); }
            _db.LearningResources.Add(model);
            await _db.SaveChangesAsync();
            foreach (var skillId in skillIds)
                _db.ResourceSkillMappings.Add(new ResourceSkillMapping { LearningResourceId = model.Id, SkillId = skillId });
            await _db.SaveChangesAsync();
            TempData["Success"] = "Resource created!";
            return RedirectToAction("Resources");
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteResource(int id)
        {
            var res = await _db.LearningResources.FindAsync(id);
            if (res != null)
            {
                _db.LearningResources.Remove(res);
                await _db.SaveChangesAsync();
                TempData["Success"] = "Resource deleted.";
            }
            return RedirectToAction("Resources");
        }

        // ====================== USERS & PERFORMANCE ======================
        public async Task<IActionResult> Users()
        {
            var users = await _userManager.Users.ToListAsync();
            var userRoles = new Dictionary<string, IList<string>>();
            foreach (var user in users)
                userRoles[user.Id] = await _userManager.GetRolesAsync(user);

            var studentProfiles = await _db.StudentProfiles
                .Include(s => s.TargetCareerRole)
                .Include(s => s.AssessmentAttempts)
                .Include(s => s.SkillScores)
                .ToDictionaryAsync(s => s.UserId, s => s);

            ViewBag.UserRoles = userRoles;
            ViewBag.StudentProfiles = studentProfiles;
            return View(users);
        }

        // ====================== MENTOR APPROVAL ======================
        public async Task<IActionResult> PendingMentors() => View(await _db.MentorProfiles.Include(m => m.User).Where(m => !m.IsApproved).ToListAsync());

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveMentor(int id)
        {
            var mentor = await _db.MentorProfiles.FindAsync(id);
            if (mentor != null) { mentor.IsApproved = true; await _db.SaveChangesAsync(); }
            TempData["Success"] = "Mentor approved!";
            return RedirectToAction("PendingMentors");
        }
    }
}
