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
    [Authorize(Roles = "Student")]
    public class AssessmentController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly AssessmentService _assessmentService;
        private readonly SkillGapService _skillGapService;
        private readonly NotificationService _notificationService;
        private readonly AuditService _auditService;
        private readonly CareerAI.Backend.Engines.SandboxExecutionEngine _sandboxEngine;

        public AssessmentController(
            ApplicationDbContext db,
            UserManager<ApplicationUser> userManager,
            AssessmentService assessmentService,
            SkillGapService skillGapService,
            NotificationService notificationService,
            AuditService auditService,
            CareerAI.Backend.Engines.SandboxExecutionEngine sandboxEngine)
        {
            _db = db;
            _userManager = userManager;
            _assessmentService = assessmentService;
            _skillGapService = skillGapService;
            _notificationService = notificationService;
            _auditService = auditService;
            _sandboxEngine = sandboxEngine;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles
                .Include(s => s.TargetCareerRole)
                .Include(s => s.AssessmentAttempts)
                .FirstOrDefaultAsync(s => s.UserId == user!.Id);

            var assessments = await _db.Assessments
                .Include(a => a.CareerRole)
                .Include(a => a.Questions)
                .Where(a => a.IsActive)
                .ToListAsync();

            ViewBag.Profile = profile;
            ViewBag.Attempts = profile?.AssessmentAttempts ?? new List<AssessmentAttempt>();
            return View(assessments);
        }

        [HttpGet]
        public async Task<IActionResult> Take(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles.FirstOrDefaultAsync(s => s.UserId == user!.Id);
            if (profile == null) return NotFound();

            var assessment = await _db.Assessments
                .Include(a => a.Questions)
                    .ThenInclude(q => q.Options)
                .Include(a => a.Questions)
                    .ThenInclude(q => q.TestCases)
                .FirstOrDefaultAsync(a => a.Id == id && a.IsActive);

            if (assessment == null) return NotFound();

            var attempt = await _assessmentService.StartAttemptAsync(profile.Id, id);
            if (attempt == null) return BadRequest();

            // Track activity
            profile.LastActiveAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            // Order questions & options for display
            var questions = assessment.Questions.OrderBy(q => q.OrderIndex).ToList();
            foreach (var q in questions)
                q.Options = q.Options.OrderBy(o => o.OrderIndex).ToList();

            var vm = new AssessmentViewModel
            {
                Assessment = assessment,
                Attempt = attempt,
                Questions = questions,
                CurrentQuestionIndex = 0
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Submit(int attemptId, IFormCollection form)
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles.FirstOrDefaultAsync(s => s.UserId == user!.Id);
            var attempt = await _db.AssessmentAttempts.FindAsync(attemptId);

            // Anti-IDOR Security: Ensure attempt belongs to currently authenticated student
            if (attempt == null || attempt.StudentProfileId != profile?.Id) return Forbid();

            // Parse MCQ and code answers from form
            var answers = new Dictionary<int, int>();
            var codeAnswers = new Dictionary<int, string>();

            foreach (var key in form.Keys)
            {
                if (key.StartsWith("q_") && int.TryParse(key[2..], out int qId))
                {
                    if (int.TryParse(form[key], out int optionId))
                        answers[qId] = optionId;
                }
                else if (key.StartsWith("code_") && int.TryParse(key[5..], out int codeQId))
                {
                    codeAnswers[codeQId] = form[key].ToString();
                }
            }

            var result = await _assessmentService.SubmitAttemptAsync(attemptId, answers, codeAnswers);

            // Recalculate skill gaps and evaluate risk status
            if (profile.TargetCareerRoleId.HasValue)
            {
                await _skillGapService.CalculateAndSaveGapsAsync(profile.Id, profile.TargetCareerRoleId.Value);
                await _skillGapService.UpdateStudentRiskStatusAsync(profile.Id);
            }

            await _notificationService.CreateAsync(user!.Id,
                $"Diagnostic Assessment Completed! Score: {result?.Score}%",
                $"You achieved {result?.Score}% on '{result?.Assessment?.Title ?? "the assessment"}'. Your competency profile has been refreshed.",
                "Success", "/Student/SkillGap");

            return RedirectToAction("Result", new { id = attemptId });
        }

        [HttpPost]
        [AllowAnonymous]
        public IActionResult RunSampleCode([FromBody] CodeRunRequest req)
        {
            if (string.IsNullOrWhiteSpace(req?.Code))
            {
                return Json(new { success = false, message = "No code provided to execute." });
            }

            var report = _sandboxEngine.EvaluateSolution(
                language: req.Language ?? "python",
                code: req.Code,
                expectedReturnPattern: req.Input
            );

            return Json(new
            {
                success = report.Success,
                output = report.Output,
                executionTimeMs = report.ExecutionTimeMs,
                memoryMb = report.MemoryUsageMb,
                passed = report.Passed
            });
        }

        [HttpGet]
        public async Task<IActionResult> Result(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles.FirstOrDefaultAsync(s => s.UserId == user!.Id);

            var attempt = await _db.AssessmentAttempts
                .Include(a => a.Assessment)
                    .ThenInclude(a => a.Questions)
                        .ThenInclude(q => q.Options)
                .Include(a => a.Answers)
                    .ThenInclude(a => a.SelectedOption)
                .Include(a => a.Assessment.Questions)
                .FirstOrDefaultAsync(a => a.Id == id && a.StudentProfileId == profile!.Id);

            if (attempt == null) return NotFound();

            var questionResults = attempt.Assessment.Questions.Select(q =>
            {
                var answer = attempt.Answers.FirstOrDefault(a => a.QuestionId == q.Id);
                return new QuestionResultItem
                {
                    Question = q,
                    SelectedOption = answer?.SelectedOption,
                    CorrectOption = q.Options.FirstOrDefault(o => o.IsCorrect),
                    IsCorrect = answer?.IsCorrect ?? false
                };
            }).ToList();

            var strengths = questionResults
                .Where(r => r.IsCorrect)
                .Select(r => r.Question.Skill?.Name ?? "General")
                .Distinct()
                .Take(3)
                .ToList();

            var weakAreas = questionResults
                .Where(r => !r.IsCorrect)
                .Select(r => r.Question.Skill?.Name ?? "General")
                .Distinct()
                .Take(3)
                .ToList();

            var vm = new AssessmentResultViewModel
            {
                Attempt = attempt,
                Assessment = attempt.Assessment,
                QuestionResults = questionResults,
                Strengths = strengths,
                WeakAreas = weakAreas
            };

            return View(vm);
        }
    }
}
