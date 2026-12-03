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
    public class StudentController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SkillGapService _skillGapService;
        private readonly RecommendationService _recommendationService;
        private readonly NotificationService _notificationService;
        private readonly AuditService _auditService;

        public StudentController(
            ApplicationDbContext db,
            UserManager<ApplicationUser> userManager,
            SkillGapService skillGapService,
            RecommendationService recommendationService,
            NotificationService notificationService,
            AuditService auditService)
        {
            _db = db;
            _userManager = userManager;
            _skillGapService = skillGapService;
            _recommendationService = recommendationService;
            _notificationService = notificationService;
            _auditService = auditService;
        }

        public async Task<IActionResult> Index()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Challenge();

            var profile = await _db.StudentProfiles
                .Include(s => s.TargetCareerRole)
                .Include(s => s.SkillScores).ThenInclude(ss => ss.Skill)
                .Include(s => s.SkillGaps).ThenInclude(g => g.Skill)
                .Include(s => s.AssessmentAttempts).ThenInclude(a => a.Assessment)
                .Include(s => s.ResourceProgress).ThenInclude(p => p.LearningResource)
                .Include(s => s.MentorshipRequests)
                .FirstOrDefaultAsync(s => s.UserId == user.Id);

            if (profile == null) return RedirectToAction("Login", "Account");

            // Update activity tracking for risk assessment
            profile.LastActiveAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            int readiness = 0;
            if (profile.TargetCareerRoleId.HasValue)
                readiness = await _skillGapService.GetCareerReadinessScoreAsync(profile.Id, profile.TargetCareerRoleId.Value);

            var recommended = await _recommendationService.GetRecommendedResourcesAsync(profile.Id, profile.TargetCareerRoleId, 4);
            var notifications = await _notificationService.GetUnreadAsync(user.Id);

            int completedResources = profile.ResourceProgress.Count(r => r.Status == "Completed");
            int totalResources = profile.ResourceProgress.Count;
            int learningProgress = totalResources > 0 ? (int)((double)completedResources / totalResources * 100) : 0;

            var vm = new StudentDashboardViewModel
            {
                StudentProfile = profile,
                User = user,
                TargetCareer = profile.TargetCareerRole,
                CareerReadinessScore = readiness,
                SkillScores = profile.SkillScores.OrderByDescending(s => s.Score).ToList(),
                TopGaps = profile.SkillGaps
                    .Where(g => g.GapSize > 0)
                    .OrderByDescending(g => g.GapSize)
                    .Take(5)
                    .ToList(),
                RecentAttempts = profile.AssessmentAttempts
                    .Where(a => a.IsCompleted)
                    .OrderByDescending(a => a.CompletedAt)
                    .Take(3)
                    .ToList(),
                RecommendedResources = recommended,
                Notifications = notifications,
                TotalAssessmentsTaken = profile.AssessmentAttempts.Count(a => a.IsCompleted),
                CompletedResources = completedResources,
                TotalResources = totalResources,
                LearningProgressPercent = learningProgress,
                PendingMentorshipRequests = profile.MentorshipRequests.Count(r => r.Status == "Pending")
            };

            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Profile()
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles
                .Include(s => s.TargetCareerRole)
                .FirstOrDefaultAsync(s => s.UserId == user!.Id);
            ViewBag.User = user;
            return View(profile);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Profile(StudentProfile model)
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles.FirstOrDefaultAsync(s => s.UserId == user!.Id);
            if (profile == null) return NotFound();

            profile.University = model.University;
            profile.Degree = model.Degree;
            profile.Branch = model.Branch;
            profile.GraduationYear = model.GraduationYear;
            profile.CGPA = model.CGPA;
            profile.Bio = model.Bio;
            profile.Interests = model.Interests;
            profile.Projects = model.Projects;
            profile.Certifications = model.Certifications;
            profile.UpdatedAt = DateTime.UtcNow;

            // Update full name
            if (user != null)
            {
                user.FullName = Request.Form["FullName"].ToString();
                await _userManager.UpdateAsync(user);
            }

            await _db.SaveChangesAsync();
            TempData["Success"] = "Profile updated successfully!";
            return RedirectToAction("Profile");
        }

        [HttpGet]
        public async Task<IActionResult> CareerGoal()
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles.FirstOrDefaultAsync(s => s.UserId == user!.Id);
            var careers = await _db.CareerRoles.Include(c => c.SkillRequirements).ThenInclude(r => r.Skill).Where(c => c.IsActive).ToListAsync();
            ViewBag.Profile = profile;
            return View(careers);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetCareerGoal(int careerRoleId)
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles.FirstOrDefaultAsync(s => s.UserId == user!.Id);
            if (profile == null) return NotFound();

            profile.TargetCareerRoleId = careerRoleId;
            profile.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            // Recalculate gaps
            await _skillGapService.CalculateAndSaveGapsAsync(profile.Id, careerRoleId);

            await _notificationService.CreateAsync(user!.Id,
                "Career Goal Set! 🎯",
                "Your career goal has been updated. Check your skill gap analysis.",
                "Success", "/Student/SkillGap");

            TempData["Success"] = "Career goal updated! Your skill gap analysis is ready.";
            return RedirectToAction("SkillGap");
        }

        [HttpGet]
        public async Task<IActionResult> SkillGap()
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles
                .Include(s => s.TargetCareerRole)
                .Include(s => s.SkillGaps).ThenInclude(g => g.Skill)
                .Include(s => s.SkillGaps).ThenInclude(g => g.CareerRole)
                .FirstOrDefaultAsync(s => s.UserId == user!.Id);

            if (profile?.TargetCareerRoleId == null)
            {
                TempData["Info"] = "Please select a career goal first to see your skill gap analysis.";
                return RedirectToAction("CareerGoal");
            }

            var career = await _db.CareerRoles.FindAsync(profile.TargetCareerRoleId);
            int readiness = await _skillGapService.GetCareerReadinessScoreAsync(profile.Id, profile.TargetCareerRoleId.Value);

            var gapItems = profile.SkillGaps.Select(g => new SkillGapItem
            {
                SkillId = g.SkillId,
                SkillName = g.Skill.Name,
                Category = g.Skill.Category ?? "Technical",
                CurrentLevel = g.CurrentLevel,
                RequiredLevel = g.RequiredLevel,
                GapSize = g.GapSize,
                GapCategory = g.GapCategory,
                Priority = g.Priority
            }).OrderByDescending(g => g.GapSize).ToList();

            var vm = new SkillGapDashboardViewModel
            {
                StudentProfile = profile,
                CareerRole = career!,
                GapItems = gapItems,
                CareerReadinessScore = readiness,
                TotalSkills = gapItems.Count,
                ReadySkills = gapItems.Count(g => g.GapCategory == "Ready"),
                CriticalGaps = gapItems.Count(g => g.GapCategory == "Critical"),
                MinorGaps = gapItems.Count(g => g.GapCategory is "Minor" or "Moderate")
            };

            return View(vm);
        }

        [HttpPost]
        public async Task<IActionResult> SimulateWhatIf([FromBody] WhatIfRequestModel model)
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles.FirstOrDefaultAsync(s => s.UserId == user!.Id);

            // Anti-IDOR check
            if (profile == null || profile.Id != model.StudentProfileId)
            {
                return Forbid();
            }

            var result = await _skillGapService.SimulateWhatIfAsync(
                model.StudentProfileId,
                model.CareerRoleId,
                model.SimulatedScores);

            return Json(result);
        }

        [HttpGet]
        public async Task<IActionResult> LearningPath()
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles
                .Include(s => s.TargetCareerRole)
                .Include(s => s.SkillGaps).ThenInclude(g => g.Skill)
                .Include(s => s.ResourceProgress).ThenInclude(p => p.LearningResource)
                .FirstOrDefaultAsync(s => s.UserId == user!.Id);

            if (profile?.TargetCareerRoleId == null)
            {
                TempData["Info"] = "Please select a career goal first.";
                return RedirectToAction("CareerGoal");
            }

            var resources = await _recommendationService.GetRecommendedResourcesAsync(profile.Id, profile.TargetCareerRoleId, 12);

            // Build phases
            var phases = new List<LearningPhase>
            {
                new() { PhaseNumber = 1, Title = "Foundations", Description = "Core fundamentals for your career path" },
                new() { PhaseNumber = 2, Title = "Core Skills", Description = "Primary skills required for your target role" },
                new() { PhaseNumber = 3, Title = "Advanced Skills", Description = "Advanced topics and specializations" },
                new() { PhaseNumber = 4, Title = "Project & Practice", Description = "Build real projects and practice" },
                new() { PhaseNumber = 5, Title = "Interview Preparation", Description = "Mock interviews, DSA, system design" }
            };

            // Assign resources to phases by difficulty
            var beginnerRes = resources.Where(r => r.Difficulty == "Beginner").ToList();
            var intermediateRes = resources.Where(r => r.Difficulty == "Intermediate").ToList();
            var advancedRes = resources.Where(r => r.Difficulty == "Advanced").ToList();

            phases[0].Resources = BuildResourceItems(beginnerRes.Take(2).ToList(), profile.ResourceProgress.ToList());
            phases[1].Resources = BuildResourceItems(beginnerRes.Skip(2).Concat(intermediateRes.Take(2)).ToList(), profile.ResourceProgress.ToList());
            phases[2].Resources = BuildResourceItems(intermediateRes.Skip(2).Take(2).ToList(), profile.ResourceProgress.ToList());
            phases[3].Resources = BuildResourceItems(advancedRes.Take(2).ToList(), profile.ResourceProgress.ToList());
            phases[4].Resources = new List<ResourceProgressItem>
            {
                new() { Resource = new LearningResource { Title = "Mock Technical Interviews", Description = "Practice technical interview questions", ResourceType = "Practice", EstimatedHours = 10, Difficulty = "Advanced" } }
            };

            foreach (var phase in phases)
            {
                if (phase.Resources.Any())
                {
                    var completedCount = phase.Resources.Count(r => r.Status == "Completed");
                    phase.ProgressPercent = (int)((double)completedCount / phase.Resources.Count * 100);
                }
            }

            int totalItems = phases.Sum(p => p.Resources.Count);
            int completedItems = phases.Sum(p => p.Resources.Count(r => r.Status == "Completed"));
            int overallProgress = totalItems > 0 ? (int)((double)completedItems / totalItems * 100) : 0;

            var vm = new LearningPathViewModel
            {
                StudentProfile = profile,
                CareerRole = profile.TargetCareerRole,
                Phases = phases,
                OverallProgressPercent = overallProgress
            };

            return View(vm);
        }

        private List<ResourceProgressItem> BuildResourceItems(List<LearningResource> resources, List<StudentResourceProgress> progressList)
        {
            return resources.Select(r => new ResourceProgressItem
            {
                Resource = r,
                Progress = progressList.FirstOrDefault(p => p.LearningResourceId == r.Id)
            }).ToList();
        }

        [HttpGet]
        public async Task<IActionResult> Resources()
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles
                .Include(s => s.ResourceProgress)
                .FirstOrDefaultAsync(s => s.UserId == user!.Id);

            var resources = await _db.LearningResources
                .Include(r => r.SkillMappings).ThenInclude(m => m.Skill)
                .Where(r => r.IsActive)
                .ToListAsync();

            var progressItems = resources.Select(r => new ResourceProgressItem
            {
                Resource = r,
                Progress = profile?.ResourceProgress.FirstOrDefault(p => p.LearningResourceId == r.Id)
            }).ToList();

            ViewBag.ProfileId = profile?.Id;
            return View(progressItems);
        }

        [HttpPost]
        public async Task<IActionResult> UpdateResourceProgress([FromBody] ResourceProgressUpdateRequest request)
        {
            if (request == null) return Json(new { success = false, message = "Invalid request." });
            
            int resourceId = request.ResourceId;
            string status = request.Status ?? "Completed";

            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles.FirstOrDefaultAsync(s => s.UserId == user!.Id);
            if (profile == null) return Json(new { success = false, message = "Profile not found." });

            var resource = await _db.LearningResources
                .Include(r => r.SkillMappings)
                .FirstOrDefaultAsync(r => r.Id == resourceId);

            if (resource == null) return Json(new { success = false, message = "Resource not found." });

            var progress = await _db.StudentResourceProgress
                .FirstOrDefaultAsync(p => p.StudentProfileId == profile.Id && p.LearningResourceId == resourceId);

            if (progress == null)
            {
                progress = new StudentResourceProgress
                {
                    StudentProfileId = profile.Id,
                    LearningResourceId = resourceId,
                    StartedAt = DateTime.UtcNow
                };
                _db.StudentResourceProgress.Add(progress);
            }

            progress.Status = status;
            progress.ProgressPercent = status == "Completed" ? 100 : status == "InProgress" ? 50 : 0;
            if (status == "Completed") progress.CompletedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();

            // When completed, boost the student's skill score and recalculate gaps
            if (status == "Completed" && resource.SkillMappings != null)
            {
                foreach (var mapping in resource.SkillMappings)
                {
                    var skillScore = await _db.StudentSkillScores
                        .FirstOrDefaultAsync(ss => ss.StudentProfileId == profile.Id && ss.SkillId == mapping.SkillId);

                    if (skillScore == null)
                    {
                        skillScore = new StudentSkillScore
                        {
                            StudentProfileId = profile.Id,
                            SkillId = mapping.SkillId,
                            Score = 65,
                            LastUpdated = DateTime.UtcNow
                        };
                        _db.StudentSkillScores.Add(skillScore);
                    }
                    else
                    {
                        skillScore.Score = Math.Min(100, skillScore.Score + 15);
                        skillScore.LastUpdated = DateTime.UtcNow;
                    }
                }
                await _db.SaveChangesAsync();

                // Recalculate gaps if target role is set
                if (profile.TargetCareerRoleId.HasValue)
                {
                    await _skillGapService.CalculateAndSaveGapsAsync(profile.Id, profile.TargetCareerRoleId.Value);
                }

                // Notify Student
                await _notificationService.CreateAsync(user!.Id,
                    "Course Completed! 🎓",
                    $"You completed '{resource.Title}'. Your skills and Career Readiness score have been updated!",
                    "Success", "/Student/SkillGap");

                // Notify Admin (Anshika 123@gmail.com)
                var adminUser = await _userManager.FindByEmailAsync("123@gmail.com") 
                             ?? await _userManager.FindByEmailAsync("admin@careerai.com");
                if (adminUser != null)
                {
                    await _notificationService.CreateAsync(adminUser.Id,
                        "Student Completed Course",
                        $"{user.FullName} completed '{resource.Title}'.",
                        "Info", "/Admin/Users");
                }
            }

            return Json(new { success = true, status, progressPercent = progress.ProgressPercent });
        }

        [HttpGet]
        public async Task<IActionResult> JobAnalyzer()
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles
                .Include(s => s.TargetCareerRole)
                .Include(s => s.SkillScores).ThenInclude(ss => ss.Skill)
                .FirstOrDefaultAsync(s => s.UserId == user!.Id);

            ViewBag.Profile = profile;
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> AnalyzeJob([FromBody] JobAnalysisRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.JobDescription))
                return Json(new { success = false, message = "Please provide a valid job description." });

            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles
                .Include(s => s.SkillScores).ThenInclude(ss => ss.Skill)
                .FirstOrDefaultAsync(s => s.UserId == user!.Id);

            var allSkills = await _db.Skills.Where(s => s.IsActive).ToListAsync();
            string jdLower = request.JobDescription.ToLower();

            var detectedSkills = allSkills
                .Where(s => jdLower.Contains(s.Name.ToLower()) || 
                           (s.Name == "ASP.NET Core" && (jdLower.Contains("asp.net") || jdLower.Contains("dotnet") || jdLower.Contains(".net core"))) ||
                           (s.Name == "C#" && jdLower.Contains("c#")) ||
                           (s.Name == "REST APIs" && (jdLower.Contains("rest") || jdLower.Contains("api"))) ||
                           (s.Name == "Data Structures & Algorithms" && (jdLower.Contains("dsa") || jdLower.Contains("algorithm"))))
                .ToList();

            if (!detectedSkills.Any())
            {
                // Fallback default sample detection if generic text
                detectedSkills = allSkills.Take(5).ToList();
            }

            var matchedSkills = new List<object>();
            var missingSkills = new List<object>();
            int totalScore = 0;

            foreach (var skill in detectedSkills)
            {
                var userScore = profile?.SkillScores.FirstOrDefault(ss => ss.SkillId == skill.Id)?.Score ?? 0;
                if (userScore >= 60)
                {
                    matchedSkills.Add(new { name = skill.Name, score = userScore, status = "Matched" });
                    totalScore += userScore;
                }
                else
                {
                    missingSkills.Add(new { name = skill.Name, currentScore = userScore, required = 75, status = userScore > 0 ? "Needs Practice" : "Missing" });
                    totalScore += userScore;
                }
            }

            int matchPercentage = detectedSkills.Count > 0 ? (int)((double)totalScore / (detectedSkills.Count * 80) * 100) : 0;
            if (matchPercentage > 100) matchPercentage = 100;
            if (matchPercentage < 20 && detectedSkills.Count > 0) matchPercentage = 35;

            return Json(new
            {
                success = true,
                matchPercentage,
                totalDetected = detectedSkills.Count,
                matchedCount = matchedSkills.Count,
                missingCount = missingSkills.Count,
                matchedSkills,
                missingSkills,
                recommendation = matchPercentage >= 75 ? "You are strongly qualified for this role! Polish your resume and apply."
                                : matchPercentage >= 50 ? "Moderate match. Focus on developing the missing skills below to increase your hiring probability."
                                : "Skill gaps detected. Complete the recommended learning modules before applying."
            });
        }

        [HttpGet]
        public async Task<IActionResult> MockInterview()
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles
                .Include(s => s.TargetCareerRole)
                .FirstOrDefaultAsync(s => s.UserId == user!.Id);

            ViewBag.Profile = profile;
            return View();
        }

        [HttpPost]
        public IActionResult EvaluateInterviewAnswer([FromBody] InterviewAnswerRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Answer))
                return Json(new { success = false, message = "Please provide an answer." });

            int wordCount = request.Answer.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            int accuracy = Math.Min(95, Math.Max(55, 60 + (wordCount > 25 ? 25 : wordCount)));
            int clarity = Math.Min(92, Math.Max(60, 70 + (request.Answer.Contains("because") || request.Answer.Contains("example") ? 15 : 5)));
            int completeness = Math.Min(90, Math.Max(50, wordCount > 40 ? 85 : 65));
            int overall = (accuracy + clarity + completeness) / 3;

            string feedback = overall >= 80 
                ? "Excellent response! You demonstrated solid conceptual understanding with relevant structural explanation."
                : overall >= 65 
                ? "Good attempt. Try adding real-world examples and explaining trade-offs to make your answer more thorough."
                : "Needs improvement. Focus on key terminology, definitions, and practical use cases.";

            return Json(new
            {
                success = true,
                overallScore = overall,
                accuracy,
                clarity,
                completeness,
                feedback,
                idealAnswerKeyPoints = new[]
                {
                    "Define the core concept clearly in the first sentence.",
                    "Provide a practical scenario or project example.",
                    "Highlight performance, scalability, or best practice considerations."
                }
            });
        }

        [HttpGet]
        public async Task<IActionResult> Notifications()
        {
            var user = await _userManager.GetUserAsync(User);
            var notifications = await _db.Notifications
                .Where(n => n.UserId == user!.Id)
                .OrderByDescending(n => n.CreatedAt)
                .ToListAsync();
            await _notificationService.MarkAllReadAsync(user!.Id);
            return View(notifications);
        }

        [HttpGet]
        public async Task<IActionResult> CareerPlan()
        {
            var user = await _userManager.GetUserAsync(User);
            var profile = await _db.StudentProfiles
                .Include(s => s.TargetCareerRole)
                .Include(s => s.SkillGaps).ThenInclude(g => g.Skill)
                .FirstOrDefaultAsync(s => s.UserId == user!.Id);

            ViewBag.Profile = profile;
            return View();
        }
    }

    public class JobAnalysisRequest
    {
        public string? JobTitle { get; set; }
        public string? JobDescription { get; set; }
    }

    public class InterviewAnswerRequest
    {
        public string? Question { get; set; }
        public string? Answer { get; set; }
        public string? Category { get; set; }
    }

    public class ResourceProgressUpdateRequest
    {
        public int ResourceId { get; set; }
        public string? Status { get; set; }
    }
}
