using CareerAI.Data;
using CareerAI.Models;
using CareerAI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CareerAI.Controllers.Api
{
    [ApiController]
    [Route("api/skills")]
    public class SkillsController : ControllerBase
    {
        private readonly ApplicationDbContext _db;
        public SkillsController(ApplicationDbContext db) => _db = db;

        [HttpGet]
        public async Task<IActionResult> GetAll() =>
            Ok(await _db.Skills.Where(s => s.IsActive).OrderBy(s => s.Name)
                .Select(s => new { s.Id, s.Name, s.Category, s.Description, s.Icon })
                .ToListAsync());
    }

    [ApiController]
    [Route("api/[controller]")]
    [Route("api/jobs")]
    public class CareersController : ControllerBase
    {
        private readonly ApplicationDbContext _db;
        public CareersController(ApplicationDbContext db) => _db = db;

        [HttpGet]
        public async Task<IActionResult> GetAll() =>
            Ok(await _db.CareerRoles.Where(c => c.IsActive)
                .Select(c => new
                {
                    c.Id,
                    c.Title,
                    c.Description,
                    c.Icon,
                    c.DemandLevel,
                    c.AverageSalary,
                    skillsCount = _db.CareerSkillRequirements.Count(r => r.CareerRoleId == c.Id)
                })
                .ToListAsync());

        [HttpGet("{id}/skills")]
        public async Task<IActionResult> GetSkills(int id) =>
            Ok(await _db.CareerSkillRequirements
                .Include(r => r.Skill)
                .Where(r => r.CareerRoleId == id)
                .Select(r => new
                {
                    r.SkillId,
                    r.Skill.Name,
                    r.RequiredLevel,
                    requiredProficiency = SkillGapService.ToLevel5(r.RequiredLevel),
                    requiredLabel = SkillGapService.GetLevelName(SkillGapService.ToLevel5(r.RequiredLevel)),
                    r.Priority
                })
                .ToListAsync());
    }

    [ApiController]
    [Route("api/[controller]")]
    [Route("api/student")]
    [Route("api/students")]
    public class StudentApiController : ControllerBase
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SkillGapService _skillGapService;
        private readonly RecommendationService _recommendationService;
        private readonly WorkPlanService _workPlanService;
        private readonly NotificationService _notifications;
        private readonly AuditService _audit;
        private readonly IDataProtectionProvider _dataProtection;
        private readonly IWebHostEnvironment _env;

        public StudentApiController(
            ApplicationDbContext db,
            UserManager<ApplicationUser> userManager,
            SkillGapService skillGapService,
            RecommendationService recommendationService,
            WorkPlanService workPlanService,
            NotificationService notifications,
            AuditService audit,
            IDataProtectionProvider dataProtection,
            IWebHostEnvironment env)
        {
            _db = db;
            _userManager = userManager;
            _skillGapService = skillGapService;
            _recommendationService = recommendationService;
            _workPlanService = workPlanService;
            _notifications = notifications;
            _audit = audit;
            _dataProtection = dataProtection;
            _env = env;
        }

        private async Task<(ApplicationUser? user, StudentProfile? profile)> ResolveStudentAsync()
        {
            ApplicationUser? user = null;
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload != null)
            {
                user = await _userManager.FindByIdAsync(payload.UserId);
            }
            else if (User?.Identity?.IsAuthenticated == true)
            {
                user = await _userManager.GetUserAsync(User);
            }
            if (user == null || !user.IsActive) return (null, null);

            var roles = await _userManager.GetRolesAsync(user);
            if (!roles.Contains("Student")) return (user, null);

            var sp = await _db.StudentProfiles
                .Include(s => s.TargetCareerRole)
                .FirstOrDefaultAsync(s => s.UserId == user.Id);
            if (sp == null)
            {
                sp = new StudentProfile { UserId = user.Id, TargetCareerRoleId = 1, LastActiveAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
                _db.StudentProfiles.Add(sp);
                await _db.SaveChangesAsync();
                sp = await _db.StudentProfiles.Include(s => s.TargetCareerRole).FirstAsync(s => s.Id == sp.Id);
            }
            return (user, sp);
        }

        [HttpGet("profile")]
        public async Task<IActionResult> GetProfile()
        {
            var (user, sp) = await ResolveStudentAsync();
            if (user == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (sp == null) return StatusCode(403, new { success = false, message = "Student role required." });

            var skills = await _db.StudentSkillScores
                .Include(s => s.Skill)
                .Where(s => s.StudentProfileId == sp.Id)
                .ToListAsync();
            var skillDtos = skills.Select(s =>
            {
                int lvl = SkillGapService.ToLevel5(s.Score);
                return new
                {
                    s.SkillId,
                    name = s.Skill.Name,
                    s.Score,
                    proficiencyLevel = lvl,
                    proficiencyLabel = SkillGapService.GetLevelName(lvl),
                    evidenceSource = string.IsNullOrWhiteSpace(s.EvidenceSource) ? "AssessmentVerified" : s.EvidenceSource,
                    s.VerificationNote
                };
            }).ToList();

            var attempts = await _db.AssessmentAttempts
                .Include(a => a.Assessment)
                .Where(a => a.StudentProfileId == sp.Id && a.IsCompleted)
                .OrderByDescending(a => a.CompletedAt)
                .Take(10)
                .Select(a => new { a.Id, a.AssessmentId, title = a.Assessment.Title, score = a.Score ?? 0, date = (a.CompletedAt ?? a.StartedAt).ToString("MMM dd, yyyy") })
                .ToListAsync();

            int readiness = sp.TargetCareerRoleId.HasValue
                ? await _skillGapService.GetCareerReadinessScoreAsync(sp.Id, sp.TargetCareerRoleId.Value)
                : 0;

            return Ok(new
            {
                success = true,
                profile = new
                {
                    user.FullName,
                    user.Email,
                    user.PhoneNumber,
                    sp.University,
                    sp.Degree,
                    sp.Branch,
                    sp.GraduationYear,
                    cgpa = sp.CGPA,
                    sp.Bio,
                    sp.Interests,
                    sp.Projects,
                    sp.Certifications,
                    targetCareerRoleId = sp.TargetCareerRoleId ?? 1,
                    targetCareerTitle = sp.TargetCareerRole?.Title ?? "Software Engineer",
                    readinessScore = readiness
                },
                skills = skillDtos,
                attempts
            });
        }

        [HttpPost("skills/confirm")]
        public async Task<IActionResult> ConfirmStudentSkills([FromBody] ConfirmSkillsDto dto)
        {
            var (user, sp) = await ResolveStudentAsync();
            if (user == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (sp == null) return StatusCode(403, new { success = false, message = "Student role required." });
            if (dto?.Skills == null || !dto.Skills.Any())
                return BadRequest(new { success = false, message = "At least one skill is required." });

            var allSkills = await _db.Skills.Where(s => s.IsActive).ToListAsync();
            string source = string.Equals(dto.Source, "ResumeExtracted", StringComparison.OrdinalIgnoreCase)
                ? "ResumeExtracted" : "SelfReported";

            var existingMap = await _db.StudentSkillScores
                .Where(ss => ss.StudentProfileId == sp.Id)
                .ToDictionaryAsync(ss => ss.SkillId);

            var matchedToConfirm = new Dictionary<int, Skill>();
            foreach (var rawName in dto.Skills.Select(x => x?.Trim()).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var skill = allSkills.FirstOrDefault(s => string.Equals(s.Name, rawName, StringComparison.OrdinalIgnoreCase))
                    ?? allSkills.FirstOrDefault(s => s.Name.Contains(rawName!, StringComparison.OrdinalIgnoreCase) || rawName!.Contains(s.Name, StringComparison.OrdinalIgnoreCase));
                if (skill != null && !matchedToConfirm.ContainsKey(skill.Id))
                    matchedToConfirm[skill.Id] = skill;
            }

            int addedOrUpdated = 0;
            int targetScore = Math.Clamp(dto.ProficiencyLevel > 0 ? Math.Min(dto.ProficiencyLevel, 2) * 20 : 35, 20, 40);
            foreach (var skill in matchedToConfirm.Values)
            {
                if (!existingMap.TryGetValue(skill.Id, out var existing))
                {
                    var created = new StudentSkillScore
                    {
                        StudentProfileId = sp.Id,
                        SkillId = skill.Id,
                        Score = targetScore,
                        AssessmentScore = 0,
                        ResumeScore = source == "ResumeExtracted" ? targetScore : 0,
                        EvidenceSource = source,
                        VerificationNote = $"{source} pending diagnostic or mentor verification",
                        LastUpdated = DateTime.UtcNow
                    };
                    _db.StudentSkillScores.Add(created);
                    existingMap[skill.Id] = created;
                    addedOrUpdated++;
                }
                else
                {
                    if (source == "ResumeExtracted")
                        existing.ResumeScore = Math.Max(existing.ResumeScore, targetScore);

                    if (existing.AssessmentScore > 0 || existing.EvidenceSource == "AssessmentVerified" || existing.EvidenceSource == "MentorVerified")
                    {
                        int baseAssess = existing.AssessmentScore > 0 ? existing.AssessmentScore : existing.Score;
                        existing.Score = Math.Clamp(Math.Max(baseAssess, Math.Min(100, (int)Math.Round(baseAssess * 0.85 + existing.ResumeScore * 0.25))), 0, 100);
                        existing.LastUpdated = DateTime.UtcNow;
                        addedOrUpdated++;
                    }
                    else if (existing.Score < targetScore)
                    {
                        existing.Score = targetScore;
                        existing.EvidenceSource = source;
                        existing.LastUpdated = DateTime.UtcNow;
                        addedOrUpdated++;
                    }
                }
            }
            await _db.SaveChangesAsync();
            if (sp.TargetCareerRoleId.HasValue)
                await _skillGapService.CalculateAndSaveGapsAsync(sp.Id, sp.TargetCareerRoleId.Value);

            return Ok(new { success = true, updatedCount = addedOrUpdated, message = $"Confirmed {addedOrUpdated} skill(s) ({source}). Complete assessments or mentor reviews to verify advanced proficiency." });
        }

        [HttpPut("profile")]
        public async Task<IActionResult> UpdateProfile([FromBody] UpdateStudentProfileDto dto)
        {
            var (user, sp) = await ResolveStudentAsync();
            if (user == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (sp == null) return StatusCode(403, new { success = false, message = "Student role required." });
            if (dto == null || string.IsNullOrWhiteSpace(dto.FullName))
                return BadRequest(new { success = false, message = "Full name is required." });
            if (dto.CGPA.HasValue && (dto.CGPA < 0 || dto.CGPA > 10))
                return BadRequest(new { success = false, message = "CGPA must be between 0 and 10." });

            user.FullName = dto.FullName.Trim();
            if (!string.IsNullOrWhiteSpace(dto.PhoneNumber)) user.PhoneNumber = dto.PhoneNumber.Trim();
            await _userManager.UpdateAsync(user);

            if (dto.University != null) sp.University = dto.University.Trim();
            if (dto.Degree != null) sp.Degree = dto.Degree.Trim();
            if (dto.Branch != null) sp.Branch = dto.Branch.Trim();
            if (dto.GraduationYear.HasValue) sp.GraduationYear = dto.GraduationYear.Value;
            if (dto.CGPA.HasValue) sp.CGPA = dto.CGPA.Value;
            if (dto.Bio != null) sp.Bio = dto.Bio.Trim();
            if (dto.Interests != null) sp.Interests = dto.Interests.Trim();
            if (dto.Projects != null) sp.Projects = dto.Projects.Trim();
            if (dto.Certifications != null) sp.Certifications = dto.Certifications.Trim();
            sp.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            await _audit.LogAsync(user.Id, user.Email, "UpdateStudentProfile", "Student", HttpContext.Connection.RemoteIpAddress?.ToString(), "Updated student profile");

            return Ok(new { success = true, message = "Student profile saved to database." });
        }

        [HttpPost("resume")]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> UploadResume(IFormFile? file)
        {
            var (user, sp) = await ResolveStudentAsync();
            if (user == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (sp == null) return StatusCode(403, new { success = false, message = "Student role required." });
            if (file == null || file.Length == 0)
                return BadRequest(new { success = false, message = "Empty or missing resume file." });
            if (file.Length > 5 * 1024 * 1024)
                return BadRequest(new { success = false, message = "Resume file exceeds 5 MB limit." });

            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (ext != ".pdf" && ext != ".txt")
                return BadRequest(new { success = false, message = "Only .pdf or .txt resumes are permitted." });

            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            var bytes = ms.ToArray();

            if (ext == ".pdf")
            {
                var header = Encoding.ASCII.GetString(bytes.Take(5).ToArray());
                if (!header.StartsWith("%PDF-", StringComparison.Ordinal))
                    return BadRequest(new { success = false, message = "Corrupted or invalid PDF file signature." });
            }

            string uploadDir = Path.Combine(_env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"), "uploads", "resumes");
            Directory.CreateDirectory(uploadDir);
            string safeName = $"{Guid.NewGuid():N}{ext}";
            string fullPath = Path.Combine(uploadDir, safeName);
            await System.IO.File.WriteAllBytesAsync(fullPath, bytes);

            string text = Encoding.UTF8.GetString(bytes);
            var knownKeywords = new[] { "C#", "Python", "Java", "JavaScript", "React", "SQL", "ASP.NET", "Docker", "Kubernetes", "AWS", "Azure", "Machine Learning", "Git", "Node.js", "HTML", "CSS" };
            var extracted = knownKeywords.Where(k => text.Contains(k, StringComparison.OrdinalIgnoreCase)).ToList();

            sp.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            await _audit.LogAsync(user.Id, user.Email, "UploadResume", "Student", HttpContext.Connection.RemoteIpAddress?.ToString(), $"Uploaded resume {safeName} ({file.Length} bytes)");

            // Explicit rule: extracted resume skills remain unverified until assessed or mentor-verified
            return Ok(new
            {
                success = true,
                storedFile = safeName,
                sizeBytes = file.Length,
                verified = false,
                extractedSkills = extracted.Select(s => new { name = s, verified = false }),
                message = "Resume stored securely. Review extracted skills below — complete assessments to verify proficiency."
            });
        }

        private static List<(Skill skill, int resumeScore, bool hasProjectDepth)> ExtractMatchingSkillsFromText(string text, List<Skill> allSkills)
        {
            string low = (text ?? string.Empty).ToLowerInvariant();
            bool hasDepth = low.Contains("project") || low.Contains("intern") || low.Contains("built") || low.Contains("developed") || low.Contains("deployed") || low.Contains("experience") || low.Contains("certified");
            int baseScore = hasDepth ? 45 : 35;

            var aliasMap = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["JavaScript"] = new[] { "javascript", "es6", "typescript", "node.js", "nodejs" },
                ["React"] = new[] { "react", "reactjs", "react.js", "next.js", "redux" },
                ["SQL"] = new[] { "sql", "mysql", "postgresql", "postgres", "sqlite", "t-sql", "dbms" },
                ["ASP.NET Core"] = new[] { "asp.net", "aspnet", ".net core", "entity framework", "ef core" },
                ["C#"] = new[] { "c#", "csharp", ".net" },
                ["Data Structures & Algorithms"] = new[] { "data structures", "algorithms", "dsa", "leetcode", "competitive programming" },
                ["REST APIs"] = new[] { "rest api", "restful", "web api", "swagger", "openapi", "postman" },
                ["Git & Version Control"] = new[] { "git", "github", "gitlab", "version control" },
                ["Cloud (AWS/Azure)"] = new[] { "aws", "azure", "gcp", "google cloud", "cloud" },
                ["Docker & Kubernetes"] = new[] { "docker", "kubernetes", "k8s", "container" },
                ["Machine Learning"] = new[] { "machine learning", "deep learning", "scikit", "pytorch", "tensorflow" },
                ["Statistics & Math"] = new[] { "statistics", "pandas", "numpy", "data analysis", "matplotlib" },
                ["Cybersecurity Fundamentals"] = new[] { "cybersecurity", "owasp", "penetration", "security", "vulnerability" },
                ["UI/UX Design"] = new[] { "ui/ux", "figma", "wireframe", "prototyping", "ux design" },
                ["Operating Systems"] = new[] { "operating system", "linux", "kernel", "multithreading", "deadlock" },
                ["OOP"] = new[] { "object-oriented", "object oriented", "oop", "solid principles", "design patterns" },
                ["C++"] = new[] { "c++", "stl", "cpp" },
                ["Python"] = new[] { "python", "django", "flask", "fastapi" },
                ["Java"] = new[] { "java", "spring boot", "jvm" }
            };

            var found = new List<(Skill, int, bool)>();
            foreach (var sk in allSkills)
            {
                bool matched = low.Contains(sk.Name.ToLowerInvariant());
                if (!matched && aliasMap.TryGetValue(sk.Name, out var aliases))
                    matched = aliases.Any(a => low.Contains(a));
                if (matched)
                    found.Add((sk, baseScore, hasDepth));
            }
            return found;
        }

        [HttpPost("analyze-resume")]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> AnalyzeResumeAndMergeSkillGap(IFormFile? file)
        {
            var (user, sp) = await ResolveStudentAsync();
            if (user == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (sp == null) return StatusCode(403, new { success = false, message = "Student role required." });

            string? resumeText = Request.HasFormContentType ? Request.Form["resumeText"].FirstOrDefault() : null;
            string content = resumeText?.Trim() ?? string.Empty;
            string sourceLabel = "Pasted Resume Text";

            if (file != null && file.Length > 0)
            {
                if (file.Length > 5 * 1024 * 1024)
                    return BadRequest(new { success = false, message = "Resume file exceeds 5 MB limit." });
                var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
                if (ext != ".pdf" && ext != ".txt")
                    return BadRequest(new { success = false, message = "Only .pdf or .txt resumes are permitted." });

                using var ms = new MemoryStream();
                await file.CopyToAsync(ms);
                var bytes = ms.ToArray();
                if (ext == ".pdf")
                {
                    var header = Encoding.ASCII.GetString(bytes.Take(5).ToArray());
                    if (!header.StartsWith("%PDF-", StringComparison.Ordinal))
                        return BadRequest(new { success = false, message = "Corrupted or invalid PDF file signature." });
                }
                content = Encoding.UTF8.GetString(bytes) + "\n" + content;
                sourceLabel = file.FileName;
            }

            if (string.IsNullOrWhiteSpace(content))
                return BadRequest(new { success = false, message = "Upload a .pdf/.txt resume or paste your resume text to analyze." });

            var allSkills = await _db.Skills.Where(s => s.IsActive).ToListAsync();
            var detected = ExtractMatchingSkillsFromText(content, allSkills);
            var existingMap = await _db.StudentSkillScores
                .Where(ss => ss.StudentProfileId == sp.Id)
                .ToDictionaryAsync(ss => ss.SkillId);

            foreach (var (sk, rScore, _) in detected)
            {
                if (!existingMap.TryGetValue(sk.Id, out var ss))
                {
                    ss = new StudentSkillScore
                    {
                        StudentProfileId = sp.Id,
                        SkillId = sk.Id,
                        AssessmentScore = 0,
                        ResumeScore = rScore,
                        Score = rScore,
                        EvidenceSource = "ResumeExtracted",
                        VerificationNote = $"Extracted from {sourceLabel} — take assessment to verify full mastery",
                        LastUpdated = DateTime.UtcNow
                    };
                    _db.StudentSkillScores.Add(ss);
                    existingMap[sk.Id] = ss;
                }
                else
                {
                    ss.ResumeScore = Math.Max(ss.ResumeScore, rScore);
                    if (ss.AssessmentScore > 0)
                    {
                        ss.Score = Math.Clamp(Math.Max(ss.AssessmentScore, Math.Min(100, (int)Math.Round(ss.AssessmentScore * 0.85 + ss.ResumeScore * 0.25))), 0, 100);
                        ss.VerificationNote = $"Combined: Assessment ({ss.AssessmentScore}%) + Resume ({ss.ResumeScore}%)";
                    }
                    else
                    {
                        ss.Score = Math.Max(ss.Score, ss.ResumeScore);
                        if (ss.EvidenceSource != "MentorVerified" && ss.EvidenceSource != "AssessmentVerified")
                            ss.EvidenceSource = "ResumeExtracted";
                        ss.VerificationNote = $"Resume evidence ({ss.ResumeScore}%) — take subject test to verify remaining mastery";
                    }
                    ss.LastUpdated = DateTime.UtcNow;
                }
            }

            sp.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            int targetId = sp.TargetCareerRoleId ?? 1;
            await _skillGapService.CalculateAndSaveGapsAsync(sp.Id, targetId);
            int readiness = await _skillGapService.GetCareerReadinessScoreAsync(sp.Id, targetId);

            await _notifications.CreateAsync(
                user.Id,
                "Resume Analyzed & Combined with Skill Gap",
                $"Detected {detected.Count} skill(s) from your resume and updated your combined readiness ({readiness}%).",
                "Success",
                "skill-gap.html",
                category: "SkillGap",
                senderUserId: user.Id);

            return Ok(new
            {
                success = true,
                detectedCount = detected.Count,
                detectedSkills = detected.Select(d => new { id = d.skill.Id, name = d.skill.Name, resumeScore = d.resumeScore, hasProjectDepth = d.hasProjectDepth }),
                readinessScore = readiness,
                message = detected.Any()
                    ? $"Resume Analyzer matched {detected.Count} skill(s) and merged them with your assessment scores! Combined readiness: {readiness}%."
                    : "Resume analyzed, but no catalog skill keywords matched. Add technical skills/projects or paste plain text."
            });
        }

        [HttpPost("career-goal")]
        public async Task<IActionResult> SetCareerGoal([FromBody] SetCareerGoalDto dto)
        {
            var (user, sp) = await ResolveStudentAsync();
            if (user == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (sp == null) return StatusCode(403, new { success = false, message = "Student role required." });

            var career = await _db.CareerRoles.FirstOrDefaultAsync(c => c.Id == dto.CareerRoleId && c.IsActive);
            if (career == null) return NotFound(new { success = false, message = "Selected career role not found." });

            bool goalChanged = sp.TargetCareerRoleId != career.Id;
            var activePlan = await _db.WorkPlans.FirstOrDefaultAsync(w => w.StudentProfileId == sp.Id && w.Status == "Active");
            bool needsDay1Reset = goalChanged || dto.RegenerateWorkPlan || activePlan == null || activePlan.CareerRoleId != career.Id;

            sp.TargetCareerRoleId = career.Id;
            sp.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            await _skillGapService.CalculateAndSaveGapsAsync(sp.Id, career.Id);
            int gapCount = await _db.SkillGaps.CountAsync(g => g.StudentProfileId == sp.Id && g.CareerRoleId == career.Id && g.GapSize > 0);
            int readiness = await _skillGapService.GetCareerReadinessScoreAsync(sp.Id, career.Id);
            var plan = await _workPlanService.GetOrCreatePlanForStudentAsync(sp.Id, career.Id, 2, forceRegenerate: needsDay1Reset);

            await _notifications.CreateAsync(
                user.Id,
                $"Career Goal Changed: {career.Title}",
                $"Skill gaps ({gapCount}), roadmap, readiness ({readiness}%), and a fresh 30-Day Work Plan starting at Day 1 are ready.",
                "Success",
                "work-plan.html",
                category: "Career",
                senderUserId: user.Id);

            return Ok(new
            {
                success = true,
                careerRoleId = career.Id,
                careerTitle = career.Title,
                readinessScore = readiness,
                gapCount,
                workPlanResetToDay1 = needsDay1Reset,
                workPlanTitle = plan.Title,
                currentDay = plan.CurrentDay
            });
        }

        [HttpGet("skill-gaps")]
        public async Task<IActionResult> GetSkillGaps([FromQuery] int? careerId = null)
        {
            var (user, sp) = await ResolveStudentAsync();
            if (user == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (sp == null) return StatusCode(403, new { success = false, message = "Student role required." });

            int targetId = careerId ?? sp.TargetCareerRoleId ?? 1;
            var career = await _db.CareerRoles.FirstOrDefaultAsync(c => c.Id == targetId);
            if (career == null) return NotFound(new { success = false, message = "Career role not found." });

            await _skillGapService.CalculateAndSaveGapsAsync(sp.Id, targetId);
            int readiness = await _skillGapService.GetCareerReadinessScoreAsync(sp.Id, targetId);

            var studentScores = await _db.StudentSkillScores
                .Where(s => s.StudentProfileId == sp.Id)
                .ToDictionaryAsync(s => s.SkillId, s => s);

            var resourceMappings = await _db.ResourceSkillMappings
                .Include(m => m.LearningResource)
                .Where(m => m.LearningResource.IsActive)
                .ToListAsync();

            var rawGaps = await _db.SkillGaps
                .Include(g => g.Skill)
                .Where(g => g.StudentProfileId == sp.Id && g.CareerRoleId == targetId)
                .OrderByDescending(g => g.GapSize)
                .ToListAsync();

            var completedAssessments = await _db.AssessmentAttempts
                .CountAsync(a => a.StudentProfileId == sp.Id && a.IsCompleted);

            static int RecommendAssessmentForSkill(string skillName)
            {
                string s = (skillName ?? "").ToLowerInvariant();
                if (s.Contains("sql") || s.Contains("database")) return 2;
                if (s.Contains("data structure") || s.Contains("algorithm")) return 3;
                if (s.Contains("asp.net") || s.Contains("rest") || s.Contains("api")) return 4;
                if (s.Contains("python") || s.Contains("statistics") || s.Contains("machine learning")) return 5;
                if (s.Contains("logical") || s.Contains("problem")) return 6;
                if (s.Contains("operating system")) return 7;
                if (s.Contains("oop")) return 8;
                if (s.Contains("java") || s.Contains("c++")) return 9;
                return 1;
            }

            var gapRows = rawGaps.Select(g =>
            {
                int cur5 = SkillGapService.ToLevel5(g.CurrentLevel);
                int req5 = Math.Max(1, SkillGapService.ToLevel5(g.RequiredLevel));
                int gap5 = Math.Max(0, req5 - cur5);
                var info = SkillGapService.ExplainSkill(g.Skill.Name, cur5, req5, g.Priority);
                studentScores.TryGetValue(g.SkillId, out var sc);
                var ev = sc != null
                    ? (string.IsNullOrWhiteSpace(sc.EvidenceSource) ? "AssessmentVerified" : sc.EvidenceSource)
                    : (g.CurrentLevel > 0 ? "AssessmentVerified" : "Unassessed");
                int assessScore = sc?.AssessmentScore ?? (ev == "AssessmentVerified" || ev == "MentorVerified" ? g.CurrentLevel : 0);
                int resumeScore = sc?.ResumeScore ?? (ev == "ResumeExtracted" ? g.CurrentLevel : 0);
                var courses = resourceMappings
                    .Where(m => m.SkillId == g.SkillId)
                    .Select(m => m.LearningResource)
                    .DistinctBy(r => r.Id)
                    .Take(3)
                    .Select(r => new
                    {
                        r.Id,
                        r.Title,
                        r.Provider,
                        r.PricingType,
                        r.IsFree,
                        r.PriceAmount,
                        r.PriceCurrency,
                        r.EstimatedHours,
                        r.Difficulty,
                        r.Url
                    })
                    .ToList();

                return new
                {
                    g.SkillId,
                    name = g.Skill.Name,
                    g.CurrentLevel,
                    g.RequiredLevel,
                    g.GapSize,
                    assessmentScore = assessScore,
                    resumeScore,
                    hasResumeEvidence = resumeScore > 0,
                    recommendedAssessmentId = RecommendAssessmentForSkill(g.Skill.Name),
                    currentProficiency = cur5,
                    requiredProficiency = req5,
                    gapLevels = gap5,
                    currentLevelLabel = SkillGapService.GetLevelName(cur5),
                    requiredLevelLabel = SkillGapService.GetLevelName(req5),
                    evidenceSource = ev,
                    g.GapCategory,
                    g.Priority,
                    careerImportance = g.Priority == "High" ? "Core Requirement (1.5x weight)" : g.Priority == "Medium" ? "Standard Requirement (1.0x weight)" : "Supporting Skill (0.75x weight)",
                    whyItMatters = info.whyItMatters,
                    plainExplanation = info.plainExplanation,
                    actionSteps = info.actionSteps,
                    verificationMethod = info.verificationMethod,
                    suggestedCourses = courses
                };
            }).ToList();

            return Ok(new
            {
                success = true,
                careerId = targetId,
                careerTitle = career.Title,
                readinessScore = readiness,
                analysisSummary = new
                {
                    completedAssessments,
                    resumeSkillsDetected = studentScores.Values.Count(s => s.ResumeScore > 0),
                    assessedSkillsCount = studentScores.Values.Count(s => s.AssessmentScore > 0 || s.EvidenceSource == "AssessmentVerified" || s.EvidenceSource == "MentorVerified"),
                    combinedSkillsCount = studentScores.Values.Count(s => s.AssessmentScore > 0 && s.ResumeScore > 0)
                },
                readinessFormula = "Combined Score combines Subject Assessments (85% core weight) + Resume Analyzer Project Evidence (up to +25% applied boost), scored 0–5 against target benchmarks.",
                scaleLegend = new[]
                {
                    new { level = 0, name = "Not Learned", desc = "You have not started learning this skill" },
                    new { level = 1, name = "Beginner", desc = "You know basic concepts" },
                    new { level = 2, name = "Basic", desc = "You can perform simple tasks with guidance" },
                    new { level = 3, name = "Intermediate", desc = "You can complete normal tasks independently" },
                    new { level = 4, name = "Advanced", desc = "You can handle complex tasks confidently" },
                    new { level = 5, name = "Expert", desc = "You can design, optimize, and guide others" }
                },
                gaps = gapRows
            });
        }

        [HttpGet("readiness")]
        public async Task<IActionResult> GetReadiness()
        {
            var (user, sp) = await ResolveStudentAsync();
            if (user == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (sp == null) return StatusCode(403, new { success = false, message = "Student role required." });
            if (!sp.TargetCareerRoleId.HasValue) return Ok(new { success = true, score = 0 });

            int score = await _skillGapService.GetCareerReadinessScoreAsync(sp.Id, sp.TargetCareerRoleId.Value);
            return Ok(new { success = true, score });
        }

        [HttpGet("recommendations")]
        public async Task<IActionResult> GetRecommendations()
        {
            var (user, sp) = await ResolveStudentAsync();
            if (user == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (sp == null) return StatusCode(403, new { success = false, message = "Student role required." });

            var careers = await _db.CareerRoles.Where(c => c.IsActive).ToListAsync();
            var recs = new List<object>();
            foreach (var c in careers)
            {
                int score = await _skillGapService.GetCareerReadinessScoreAsync(sp.Id, c.Id);
                var reqSkills = await _db.CareerSkillRequirements.Include(r => r.Skill).Where(r => r.CareerRoleId == c.Id).Select(r => r.Skill.Name).ToListAsync();
                recs.Add(new
                {
                    c.Id,
                    c.Title,
                    c.Description,
                    c.DemandLevel,
                    c.AverageSalary,
                    c.Icon,
                    readinessScore = score,
                    isCurrentGoal = sp.TargetCareerRoleId == c.Id,
                    requiredSkills = reqSkills
                });
            }

            return Ok(new { success = true, recommendations = recs.OrderByDescending(x => ((dynamic)x).readinessScore).ToList() });
        }

        [HttpGet("resources-progress")]
        public async Task<IActionResult> GetResourceProgress()
        {
            var (user, sp) = await ResolveStudentAsync();
            if (user == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (sp == null) return StatusCode(403, new { success = false, message = "Student role required." });

            var saved = await _db.StudentResourceProgress
                .Where(p => p.StudentProfileId == sp.Id)
                .Select(p => new { p.LearningResourceId, p.Status, p.ProgressPercent })
                .ToListAsync();

            return Ok(new { success = true, items = saved });
        }

        [HttpGet("recommended-courses")]
        public async Task<IActionResult> GetRecommendedCourses()
        {
            var (user, sp) = await ResolveStudentAsync();
            if (user == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (sp == null) return StatusCode(403, new { success = false, message = "Student role required." });

            int careerId = sp.TargetCareerRoleId ?? 1;
            await _skillGapService.CalculateAndSaveGapsAsync(sp.Id, careerId);
            var missingSkills = await _db.SkillGaps
                .Include(g => g.Skill)
                .Where(g => g.StudentProfileId == sp.Id && g.CareerRoleId == careerId && g.GapSize > 0)
                .OrderByDescending(g => g.GapSize)
                .ToListAsync();
            var missingIds = missingSkills.Select(g => g.SkillId).ToHashSet();

            var assignments = await _db.MentorResourceAssignments
                .Include(a => a.MentorProfile).ThenInclude(m => m.User)
                .Include(a => a.LearningResource)
                .Include(a => a.Skill)
                .Where(a => a.StudentProfileId == sp.Id)
                .OrderByDescending(a => a.AssignedAt)
                .ToListAsync();

            var progressMap = await _db.StudentResourceProgress
                .Where(p => p.StudentProfileId == sp.Id)
                .ToDictionaryAsync(p => p.LearningResourceId, p => p);

            var allResources = await _db.LearningResources
                .Include(r => r.SkillMappings).ThenInclude(m => m.Skill)
                .Where(r => r.IsActive)
                .ToListAsync();

            var recommended = allResources
                .Select(r =>
                {
                    var matchedSkills = r.SkillMappings.Where(m => missingIds.Contains(m.SkillId)).Select(m => m.Skill.Name).ToList();
                    bool matchesCareer = r.TargetCareerRoleId == careerId;
                    int score = (matchedSkills.Count * 10) + (matchesCareer ? 8 : 0) + (assignments.Any(a => a.LearningResourceId == r.Id) ? 20 : 0);
                    progressMap.TryGetValue(r.Id, out var pr);
                    return new
                    {
                        r.Id,
                        r.Title,
                        r.Description,
                        r.Provider,
                        r.ResourceType,
                        r.Difficulty,
                        r.EstimatedHours,
                        r.IsFree,
                        r.PricingType,
                        r.PriceAmount,
                        r.PriceCurrency,
                        r.HasCertificate,
                        r.Language,
                        r.Category,
                        r.Url,
                        r.AddedByRole,
                        lastVerifiedAt = r.LastVerifiedAt?.ToString("MMM dd, yyyy"),
                        skills = r.SkillMappings.Select(m => new { id = m.SkillId, name = m.Skill.Name }).ToList(),
                        matchedGapSkills = matchedSkills,
                        relevanceScore = score,
                        progressStatus = pr?.Status ?? "NotStarted",
                        progressPercent = pr?.ProgressPercent ?? 0
                    };
                })
                .OrderByDescending(x => x.relevanceScore)
                .ThenBy(x => x.EstimatedHours)
                .ToList();

            return Ok(new
            {
                success = true,
                targetCareerRoleId = careerId,
                assignedByMentor = assignments.Select(a => new
                {
                    a.Id,
                    resourceId = a.LearningResourceId,
                    title = a.LearningResource.Title,
                    description = a.LearningResource.Description,
                    provider = a.LearningResource.Provider,
                    resourceType = a.LearningResource.ResourceType,
                    pricingType = a.LearningResource.PricingType,
                    isFree = a.LearningResource.IsFree,
                    priceAmount = a.LearningResource.PriceAmount,
                    priceCurrency = a.LearningResource.PriceCurrency,
                    difficulty = a.LearningResource.Difficulty,
                    estimatedHours = a.LearningResource.EstimatedHours,
                    url = a.LearningResource.Url,
                    skillName = a.Skill?.Name,
                    mentorName = a.MentorProfile.User.FullName,
                    a.MentorNote,
                    status = a.Status,
                    assignedAt = a.AssignedAt.ToString("MMM dd, yyyy")
                }),
                courses = recommended
            });
        }

        [HttpGet("dashboard-summary")]
        public async Task<IActionResult> GetDashboardSummary()
        {
            var (user, sp) = await ResolveStudentAsync();
            if (user == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (sp == null) return StatusCode(403, new { success = false, message = "Student role required." });

            int careerId = sp.TargetCareerRoleId ?? 1;
            var gaps = await _db.SkillGaps.Where(g => g.StudentProfileId == sp.Id && g.CareerRoleId == careerId).ToListAsync();
            if (!gaps.Any())
            {
                await _skillGapService.CalculateAndSaveGapsAsync(sp.Id, careerId);
                gaps = await _db.SkillGaps.Where(g => g.StudentProfileId == sp.Id && g.CareerRoleId == careerId).ToListAsync();
            }
            int readiness = await _skillGapService.GetCareerReadinessScoreAsync(sp.Id, careerId);
            int matchedCount = gaps.Count(g => g.GapSize <= 0);
            int missingCount = gaps.Count(g => g.GapSize > 0);

            var attempts = await _db.AssessmentAttempts.Where(a => a.StudentProfileId == sp.Id && a.IsCompleted).ToListAsync();
            int totalAssessments = await _db.Assessments.CountAsync(a => a.IsActive);
            int avgScore = attempts.Any() ? (int)Math.Round(attempts.Average(a => a.Score ?? 0)) : 0;

            var progressRows = await _db.StudentResourceProgress.Where(p => p.StudentProfileId == sp.Id).ToListAsync();
            int coursesCompleted = progressRows.Count(p => p.Status == "Completed");
            int coursesStarted = progressRows.Count(p => p.Status == "InProgress" || p.Status == "Completed");
            int totalResources = await _db.LearningResources.CountAsync(r => r.IsActive);

            var plan = await _workPlanService.GetOrCreatePlanForStudentAsync(sp.Id, careerId, 2);
            var activeDay = plan.Days.FirstOrDefault(d => d.DayNumber == plan.CurrentDay) ?? plan.Days.FirstOrDefault();
            int dailyDone = activeDay?.Tasks.Count(t => t.Status == "Approved" || t.Status == "Submitted") ?? 0;
            int dailyTotal = activeDay?.Tasks.Count ?? 0;

            var activeReq = await _db.MentorshipRequests
                .Include(r => r.MentorProfile).ThenInclude(m => m.User)
                .Where(r => r.StudentProfileId == sp.Id && r.Status == "Accepted")
                .OrderByDescending(r => r.RespondedAt ?? r.RequestedAt)
                .FirstOrDefaultAsync();

            MentorSession? nextSession = null;
            if (activeReq != null)
            {
                nextSession = await _db.MentorSessions
                    .Where(s => s.MentorshipRequestId == activeReq.Id && s.Status == "Scheduled")
                    .OrderBy(s => s.ScheduledAt)
                    .FirstOrDefaultAsync();
            }

            var recentFeedback = await _db.MentorFeedbacks
                .Where(f => f.StudentProfileId == sp.Id)
                .OrderByDescending(f => f.CreatedAt)
                .Take(3)
                .Select(f => new { f.Comments, f.Rating, date = f.CreatedAt.ToString("MMM dd, yyyy") })
                .ToListAsync();

            return Ok(new
            {
                success = true,
                careerTitle = sp.TargetCareerRole?.Title ?? "Software Engineer",
                graduationYear = sp.GraduationYear,
                cgpa = sp.CGPA,
                readinessScore = readiness,
                assessmentsCompleted = attempts.Select(a => a.AssessmentId).Distinct().Count(),
                totalAssessments,
                avgAssessmentScore = avgScore,
                matchedSkillsCount = matchedCount,
                missingSkillsCount = missingCount,
                coursesCompleted,
                coursesStarted,
                coursesSaved = progressRows.Count,
                totalCourses = totalResources,
                workPlanProgress = plan.OverallProgress,
                workPlanDay = plan.CurrentDay,
                workPlanTotalDays = plan.TotalDays,
                dailyTasksDone = dailyDone,
                dailyTasksTotal = dailyTotal,
                activeMentorName = activeReq?.MentorProfile.User.FullName,
                nextSessionText = nextSession != null ? $"{nextSession.ScheduledAt:MMM dd, hh:mm tt}" : null,
                recentFeedback
            });
        }

        [HttpGet("learning-roadmap")]
        public async Task<IActionResult> GetLearningRoadmap()
        {
            var (user, sp) = await ResolveStudentAsync();
            if (user == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (sp == null) return StatusCode(403, new { success = false, message = "Student role required." });

            int careerId = sp.TargetCareerRoleId ?? 1;
            var career = await _db.CareerRoles.FindAsync(careerId);
            await _skillGapService.CalculateAndSaveGapsAsync(sp.Id, careerId);

            var gaps = await _db.SkillGaps
                .Include(g => g.Skill)
                .Where(g => g.StudentProfileId == sp.Id && g.CareerRoleId == careerId)
                .OrderByDescending(g => g.GapSize)
                .ToListAsync();

            var plan = await _workPlanService.GetOrCreatePlanForStudentAsync(sp.Id, careerId, 2);
            var mappings = await _db.ResourceSkillMappings
                .Include(m => m.LearningResource)
                .Where(m => m.LearningResource.IsActive)
                .ToListAsync();

            var phases = new List<object>();
            int weekNum = 1;
            foreach (var g in gaps)
            {
                bool done = g.GapSize <= 0;
                int cur5 = SkillGapService.ToLevel5(g.CurrentLevel);
                int req5 = Math.Max(1, SkillGapService.ToLevel5(g.RequiredLevel));
                var info = SkillGapService.ExplainSkill(g.Skill.Name, cur5, req5, g.Priority);
                var matchedCourse = mappings.Where(m => m.SkillId == g.SkillId).Select(m => m.LearningResource).FirstOrDefault();
                var relatedDays = plan.Days.Where(d => d.Title.Contains(g.Skill.Name, StringComparison.OrdinalIgnoreCase)).ToList();

                phases.Add(new
                {
                    week = weekNum++,
                    skillId = g.SkillId,
                    title = g.Skill.Name,
                    description = info.plainExplanation,
                    priority = g.Priority,
                    done,
                    currentProficiency = cur5,
                    requiredProficiency = req5,
                    tasks = info.actionSteps,
                    recommendedResource = matchedCourse == null ? null : new
                    {
                        matchedCourse.Id,
                        matchedCourse.Title,
                        matchedCourse.Provider,
                        matchedCourse.EstimatedHours,
                        matchedCourse.Difficulty,
                        matchedCourse.PricingType,
                        matchedCourse.PriceAmount,
                        matchedCourse.PriceCurrency,
                        matchedCourse.Url
                    },
                    workPlanDaysLinked = relatedDays.Count
                });
            }

            phases.Add(new
            {
                week = weekNum,
                skillId = 0,
                title = $"{career?.Title ?? "Career"} Capstone & Mock Interviews",
                description = "Consolidate portfolio projects, submit deliverables for Mentor verification, and complete readiness checks.",
                priority = "High",
                done = plan.OverallProgress >= 90,
                currentProficiency = plan.OverallProgress / 20,
                requiredProficiency = 5,
                tasks = new[] { "Build end-to-end capstone project", "Submit GitHub repository for Mentor review", "Complete timed mock interview", "Update CareerPath resume & skills" },
                recommendedResource = (object?)null,
                workPlanDaysLinked = plan.Days.Count
            });

            var completedTasksCount = plan.Days.SelectMany(d => d.Tasks).Count(t => t.Status == "Approved" || t.Status == "Submitted");
            var totalTasksCount = plan.Days.SelectMany(d => d.Tasks).Count();

            return Ok(new
            {
                success = true,
                careerTitle = career?.Title ?? "Full Stack Developer",
                overallProgress = plan.OverallProgress,
                phasesCompleted = phases.Count(p => (bool)((dynamic)p).done),
                totalPhases = phases.Count,
                tasksCompleted = completedTasksCount,
                totalTasks = totalTasksCount,
                phases
            });
        }

        [HttpPost("resources/{resourceId}/toggle")]
        public async Task<IActionResult> ToggleResourceProgress(int resourceId, [FromBody] ToggleResourceDto? dto)
        {
            var (user, sp) = await ResolveStudentAsync();
            if (user == null) return Unauthorized(new { success = false, message = "Authentication required." });
            if (sp == null) return StatusCode(403, new { success = false, message = "Student role required." });

            var resExists = await _db.LearningResources.AnyAsync(r => r.Id == resourceId);
            if (!resExists) return NotFound(new { success = false, message = "Learning resource not found." });

            var existing = await _db.StudentResourceProgress
                .FirstOrDefaultAsync(p => p.StudentProfileId == sp.Id && p.LearningResourceId == resourceId);
            bool savedNow;
            string finalStatus = "InProgress";
            if (existing != null && string.IsNullOrWhiteSpace(dto?.Status))
            {
                _db.StudentResourceProgress.Remove(existing);
                savedNow = false;
                finalStatus = "NotStarted";
            }
            else if (existing != null)
            {
                finalStatus = dto!.Status!;
                existing.Status = finalStatus;
                existing.ProgressPercent = dto.ProgressPercent ?? (finalStatus == "Completed" ? 100 : finalStatus == "InProgress" ? 50 : 0);
                existing.CompletedAt = finalStatus == "Completed" ? DateTime.UtcNow : null;
                savedNow = true;
            }
            else
            {
                finalStatus = string.IsNullOrWhiteSpace(dto?.Status) ? "InProgress" : dto.Status;
                _db.StudentResourceProgress.Add(new StudentResourceProgress
                {
                    StudentProfileId = sp.Id,
                    LearningResourceId = resourceId,
                    Status = finalStatus,
                    ProgressPercent = dto?.ProgressPercent ?? (finalStatus == "Completed" ? 100 : 25),
                    StartedAt = DateTime.UtcNow,
                    CompletedAt = finalStatus == "Completed" ? DateTime.UtcNow : null
                });
                savedNow = true;
            }

            var mentorAssign = await _db.MentorResourceAssignments
                .FirstOrDefaultAsync(a => a.StudentProfileId == sp.Id && a.LearningResourceId == resourceId);
            if (mentorAssign != null)
            {
                mentorAssign.Status = finalStatus == "Completed" ? "Completed" : (savedNow ? "InProgress" : "Assigned");
            }

            await _db.SaveChangesAsync();

            return Ok(new { success = true, saved = savedNow, status = finalStatus, resourceId });
        }
    }

    public class UpdateStudentProfileDto
    {
        public string FullName { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
        public string? University { get; set; }
        public string? Degree { get; set; }
        public string? Branch { get; set; }
        public int? GraduationYear { get; set; }
        public decimal? CGPA { get; set; }
        public string? Bio { get; set; }
        public string? Interests { get; set; }
        public string? Projects { get; set; }
        public string? Certifications { get; set; }
    }

    public class SetCareerGoalDto
    {
        public int CareerRoleId { get; set; }
        public bool RegenerateWorkPlan { get; set; } = false;
    }

    public class ToggleResourceDto
    {
        public string? Status { get; set; }
        public int? ProgressPercent { get; set; }
    }

    public class ConfirmSkillsDto
    {
        public List<string> Skills { get; set; } = new();
        public string? Source { get; set; }
        public int ProficiencyLevel { get; set; } = 2;
    }

    [ApiController]
    [Route("api/[controller]")]
    public class ChatbotController : ControllerBase
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IDataProtectionProvider _dataProtection;

        public ChatbotController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, IDataProtectionProvider dataProtection)
        {
            _db = db;
            _userManager = userManager;
            _dataProtection = dataProtection;
        }

        [HttpPost("ask")]
        public async Task<IActionResult> Ask([FromBody] ChatRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Message))
                return BadRequest(new { success = false, reply = "Please ask a question." });

            ApplicationUser? user = null;
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload != null) user = await _userManager.FindByIdAsync(payload.UserId);
            else if (User?.Identity?.IsAuthenticated == true) user = await _userManager.GetUserAsync(User);

            if (user == null)
                return Unauthorized(new { success = false, reply = "Please sign in to access your personalized CareerAI assistant." });

            // Strictly load only authenticated user's own profile & assessment context
            var profile = await _db.StudentProfiles
                .Include(s => s.TargetCareerRole)
                .Include(s => s.SkillGaps).ThenInclude(g => g.Skill)
                .Include(s => s.AssessmentAttempts)
                .FirstOrDefaultAsync(s => s.UserId == user.Id);

            string reply = GenerateReply(request.Message.ToLower(), profile, user);
            return Ok(new { success = true, reply });
        }

        private string GenerateReply(string message, StudentProfile? profile, ApplicationUser user)
        {
            string name = user.FullName?.Split(' ')[0] ?? "there";
            string career = profile?.TargetCareerRole?.Title ?? "your target career";
            int completedTests = profile?.AssessmentAttempts.Count(a => a.IsCompleted) ?? 0;

            if (message.Contains("career") && (message.Contains("suggest") || message.Contains("recommend") || message.Contains("choose")))
                return $"Hi {name}! Your current target career is **{career}** ({completedTests} completed assessment(s)). Visit Career Discovery to compare live readiness scores across all industry profiles.";

            if (message.Contains("skill gap") || message.Contains("gap"))
            {
                var topGaps = profile?.SkillGaps
                    .Where(g => g.GapSize > 0)
                    .OrderByDescending(g => g.GapSize)
                    .Take(3)
                    .Select(g => $"{g.Skill.Name} (-{g.GapSize}%)")
                    .ToList();

                if (topGaps?.Any() == true)
                    return $"Your top skill gaps for **{career}** are:\n1. {string.Join("\n1. ", topGaps)}\n\nFocus on these in your Daily Work Plan first to boost your career readiness.";

                return completedTests == 0
                    ? $"You haven't completed any diagnostic assessments yet, so skill verification data is still empty. Complete an assessment first to measure your gaps accurately."
                    : $"Great job! You have no critical skill gaps flagged right now for **{career}**.";
            }

            if (message.Contains("learn next") || message.Contains("study next") || message.Contains("what should i") || message.Contains("plan"))
            {
                var criticalGap = profile?.SkillGaps
                    .Where(g => g.GapCategory == "Critical" || g.GapCategory == "Moderate")
                    .OrderByDescending(g => g.GapSize)
                    .FirstOrDefault();

                if (criticalGap != null)
                    return $"For **{career}**, focus on **{criticalGap.Skill.Name}** next (gap: {criticalGap.GapSize} pts). Check your 30-Day Daily Work Plan and Learning Path for curated tasks.";

                return $"Open your Daily Work Plan to complete today's active tasks and advance to the next day.";
            }

            if (message.Contains("mentor") || message.Contains("guidance"))
                return $"Go to **Find Mentors** to request counselling or open your active **Mentorship Workspace** to chat and schedule sessions for **{career}**.";

            return $"Hi {name}! Based on your **{career}** track ({completedTests} completed assessment(s)), ask me about your **skill gaps**, **what to study next**, **30-day work plan**, or **mentorship guidance**.";
        }
    }

    public class ChatRequest
    {
        public string Message { get; set; } = string.Empty;
    }

    [ApiController]
    [Route("api/[controller]")]
    [Route("api/resources")]
    public class ResourcesApiController : ControllerBase
    {
        private readonly ApplicationDbContext _db;
        public ResourcesApiController(ApplicationDbContext db) => _db = db;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] int? skillId, [FromQuery] int? careerId, [FromQuery] string? difficulty, [FromQuery] string? pricingType) =>
            Ok(await _db.LearningResources
                .Include(r => r.SkillMappings).ThenInclude(m => m.Skill)
                .Where(r => r.IsActive
                    && (skillId == null || r.SkillMappings.Any(m => m.SkillId == skillId))
                    && (careerId == null || r.TargetCareerRoleId == careerId)
                    && (difficulty == null || r.Difficulty == difficulty)
                    && (pricingType == null || r.PricingType == pricingType))
                .Select(r => new
                {
                    r.Id,
                    r.Title,
                    r.Description,
                    r.ResourceType,
                    r.Difficulty,
                    r.EstimatedHours,
                    r.Provider,
                    r.IsFree,
                    r.PricingType,
                    r.PriceAmount,
                    r.PriceCurrency,
                    r.Category,
                    r.HasCertificate,
                    r.Language,
                    r.TargetCareerRoleId,
                    r.AddedByRole,
                    lastVerifiedAt = r.LastVerifiedAt != null ? r.LastVerifiedAt.Value.ToString("MMM dd, yyyy") : null,
                    r.Url,
                    skills = r.SkillMappings.Select(m => new { id = m.SkillId, name = m.Skill.Name }).ToList()
                })
                .ToListAsync());
    }

    [ApiController]
    [Route("api/assessments")]
    [Route("api/[controller]")]
    public class AssessmentsApiController : ControllerBase
    {
        private readonly ApplicationDbContext _db;
        private readonly SkillGapService _skillGapService;
        private readonly NotificationService _notifications;
        private readonly IDataProtectionProvider _dataProtection;

        public AssessmentsApiController(
            ApplicationDbContext db,
            SkillGapService skillGapService,
            NotificationService notifications,
            IDataProtectionProvider dataProtection)
        {
            _db = db;
            _skillGapService = skillGapService;
            _notifications = notifications;
            _dataProtection = dataProtection;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            Dictionary<int, int> myScores = new();
            if (payload != null)
            {
                var sp = await _db.StudentProfiles.FirstOrDefaultAsync(s => s.UserId == payload.UserId);
                if (sp != null)
                {
                    var attempts = await _db.AssessmentAttempts
                        .Where(a => a.StudentProfileId == sp.Id && a.IsCompleted)
                        .OrderByDescending(a => a.CompletedAt)
                        .ToListAsync();
                    foreach (var at in attempts)
                        myScores.TryAdd(at.AssessmentId, at.Score ?? 0);
                }
            }

            var list = await _db.Assessments.Where(a => a.IsActive)
                .Select(a => new
                {
                    a.Id,
                    a.Title,
                    a.Description,
                    a.Category,
                    a.Difficulty,
                    duration = a.DurationMinutes,
                    questions = a.Questions.Count,
                    icon = a.Category == "Aptitude" ? "fa-lightbulb" : "fa-laptop-code"
                })
                .ToListAsync();

            return Ok(list.Select(a => new
            {
                a.Id,
                a.Title,
                a.Description,
                a.Category,
                a.Difficulty,
                a.duration,
                a.questions,
                a.icon,
                status = myScores.ContainsKey(a.Id) ? "completed" : "pending",
                score = myScores.TryGetValue(a.Id, out var sc) ? (int?)sc : null
            }));
        }

        [HttpGet("{id}/questions")]
        public async Task<IActionResult> GetQuestions(int id)
        {
            var assessment = await _db.Assessments
                .Include(a => a.Questions).ThenInclude(q => q.Options)
                .FirstOrDefaultAsync(a => a.Id == id && a.IsActive);
            if (assessment == null) return NotFound(new { success = false, message = "Assessment not found." });

            return Ok(new
            {
                success = true,
                assessment = new { assessment.Id, assessment.Title, assessment.Category, assessment.Difficulty, assessment.DurationMinutes },
                questions = assessment.Questions.Select(q => new
                {
                    q.Id,
                    text = q.QuestionText,
                    q.QuestionType,
                    marks = 1,
                    options = q.Options.Select(o => new { o.Id, o.OptionText }) // Do not leak IsCorrect before submission
                })
            });
        }

        [HttpPost("submit")]
        public async Task<IActionResult> SubmitQuickAssessment([FromBody] SubmitAssessmentApiDto dto)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized(new { success = false, message = "Sign in to save assessment results." });
            if (dto == null)
                return BadRequest(new { success = false, message = "Assessment submission payload is required." });

            var sp = await _db.StudentProfiles.Include(s => s.User).FirstOrDefaultAsync(s => s.UserId == payload.UserId);
            if (sp == null) return NotFound();

            var assessment = await _db.Assessments
                .Include(a => a.Questions).ThenInclude(q => q.Options)
                .FirstOrDefaultAsync(a => a.Id == dto.AssessmentId);
            if (assessment == null) return NotFound(new { success = false, message = "Assessment not found." });

            bool hasOptionAnswers = dto.Answers != null && dto.Answers.Any();
            int correctCount = dto.CorrectCount;
            int totalQuestions = dto.TotalQuestions > 0 ? dto.TotalQuestions : (assessment.Questions.Count > 0 ? assessment.Questions.Count : 10);
            double percentageScore = dto.PercentageScore;
            var perSkillStats = new Dictionary<int, (int right, int total)>();
            var answerEntities = new List<AssessmentAnswer>();

            if (hasOptionAnswers)
            {
                var qList = assessment.Questions.Where(q => q.QuestionType == "MCQ").ToList();
                if (!qList.Any()) qList = assessment.Questions.ToList();
                totalQuestions = qList.Count > 0 ? qList.Count : Math.Max(1, dto.Answers!.Count);
                correctCount = 0;

                foreach (var q in qList)
                {
                    var submitted = dto.Answers!.FirstOrDefault(a => a.QuestionId == q.Id);
                    var correctOpt = q.Options.FirstOrDefault(o => o.IsCorrect);
                    bool isCorrect = submitted?.SelectedOptionId != null && correctOpt != null && submitted.SelectedOptionId.Value == correctOpt.Id;
                    if (isCorrect) correctCount++;

                    if (q.SkillId.HasValue)
                    {
                        perSkillStats.TryGetValue(q.SkillId.Value, out var cur);
                        perSkillStats[q.SkillId.Value] = (cur.right + (isCorrect ? 1 : 0), cur.total + 1);
                    }

                    answerEntities.Add(new AssessmentAnswer
                    {
                        QuestionId = q.Id,
                        SelectedOptionId = submitted?.SelectedOptionId,
                        IsCorrect = isCorrect
                    });
                }
                percentageScore = totalQuestions > 0 ? Math.Round(correctCount * 100.0 / totalQuestions) : 0;
            }
            else if (dto.PercentageScore < 0 || dto.PercentageScore > 100 || dto.CorrectCount < 0)
            {
                return BadRequest(new { success = false, message = "Valid score (0-100) is required." });
            }

            int pct = Math.Clamp((int)Math.Round(percentageScore), 0, 100);
            var attempt = new AssessmentAttempt
            {
                StudentProfileId = sp.Id,
                AssessmentId = assessment.Id,
                CorrectAnswers = correctCount,
                TotalQuestions = totalQuestions,
                Score = pct,
                IsCompleted = true,
                StartedAt = DateTime.UtcNow.AddMinutes(-15),
                CompletedAt = DateTime.UtcNow
            };
            _db.AssessmentAttempts.Add(attempt);
            await _db.SaveChangesAsync();

            if (answerEntities.Any())
            {
                foreach (var ae in answerEntities) ae.AttemptId = attempt.Id;
                _db.AssessmentAnswers.AddRange(answerEntities);
            }

            // Upsert relevant skill scores from per-question SkillIds + subject keyword matching
            var allSkills = await _db.Skills.ToListAsync();
            var haystack = $"{assessment.Title} {assessment.Category} {assessment.Description}".ToLowerInvariant();
            var skillTargets = new Dictionary<int, int>();

            foreach (var kv in perSkillStats)
            {
                int skPct = kv.Value.total > 0 ? (int)Math.Round(kv.Value.right * 100.0 / kv.Value.total) : pct;
                skillTargets[kv.Key] = Math.Max(10, skPct);
            }

            var matchedSkills = allSkills.Where(s =>
            {
                var sn = s.Name.ToLowerInvariant();
                if (haystack.Contains(sn)) return true;
                if (sn == "javascript" && (haystack.Contains("web") || haystack.Contains("full stack") || haystack.Contains("frontend") || haystack.Contains(" js "))) return true;
                if (sn == "sql" && (haystack.Contains("database") || haystack.Contains("dbms"))) return true;
                if ((sn == "dsa" || sn.Contains("data structures")) && (haystack.Contains("data structure") || haystack.Contains("algorithm") || haystack.Contains("coding"))) return true;
                if (sn == "oop" && (haystack.Contains("object-oriented") || haystack.Contains("design pattern"))) return true;
                if ((sn == "rest apis" || sn == "asp.net core") && (haystack.Contains("api") || haystack.Contains("asp.net") || haystack.Contains("backend"))) return true;
                if ((sn == "logical reasoning" || sn == "problem solving") && (haystack.Contains("aptitude") || haystack.Contains("reasoning"))) return true;
                if (sn.Contains("statistics") && (haystack.Contains("data analysis") || haystack.Contains("python"))) return true;
                if (sn == "system design" && (haystack.Contains("architecture") || haystack.Contains("scalability"))) return true;
                return false;
            }).ToList();

            if (!matchedSkills.Any() && !skillTargets.Any() && sp.TargetCareerRoleId.HasValue)
            {
                var roleSkillIds = await _db.CareerSkillRequirements
                    .Where(r => r.CareerRoleId == sp.TargetCareerRoleId.Value)
                    .OrderByDescending(r => r.RequiredLevel)
                    .Select(r => r.SkillId)
                    .Take(2)
                    .ToListAsync();
                matchedSkills = allSkills.Where(s => roleSkillIds.Contains(s.Id)).ToList();
            }

            foreach (var sk in matchedSkills)
                skillTargets.TryAdd(sk.Id, Math.Clamp(pct, 10, 100));

            foreach (var kv in skillTargets)
            {
                int newAssessScore = Math.Clamp(kv.Value, 10, 100);
                var existing = await _db.StudentSkillScores
                    .FirstOrDefaultAsync(ss => ss.StudentProfileId == sp.Id && ss.SkillId == kv.Key);
                if (existing == null)
                {
                    _db.StudentSkillScores.Add(new StudentSkillScore
                    {
                        StudentProfileId = sp.Id,
                        SkillId = kv.Key,
                        AssessmentScore = newAssessScore,
                        ResumeScore = 0,
                        Score = newAssessScore,
                        EvidenceSource = "AssessmentVerified",
                        VerificationNote = $"Scored {pct}% in {assessment.Title}",
                        LastUpdated = DateTime.UtcNow
                    });
                }
                else
                {
                    existing.AssessmentScore = Math.Max(existing.AssessmentScore, newAssessScore);
                    int blended = existing.ResumeScore > 0
                        ? Math.Max(existing.AssessmentScore, Math.Min(100, (int)Math.Round(existing.AssessmentScore * 0.85 + existing.ResumeScore * 0.25)))
                        : existing.AssessmentScore;
                    existing.Score = Math.Clamp(Math.Max(existing.Score, blended), 0, 100);
                    existing.EvidenceSource = existing.EvidenceSource == "MentorVerified" ? "MentorVerified" : "AssessmentVerified";
                    existing.VerificationNote = existing.ResumeScore > 0
                        ? $"Scored {pct}% in {assessment.Title} + Resume ({existing.ResumeScore}%)"
                        : $"Scored {pct}% in {assessment.Title}";
                    existing.LastUpdated = DateTime.UtcNow;
                }
            }
            await _db.SaveChangesAsync();

            if (sp.TargetCareerRoleId.HasValue)
                await _skillGapService.CalculateAndSaveGapsAsync(sp.Id, sp.TargetCareerRoleId.Value);

            await _notifications.CreateAsync(
                sp.UserId,
                $"Assessment Completed: {assessment.Title}",
                $"You scored {pct}% ({correctCount}/{totalQuestions}). Your skill gaps and readiness score have been recalculated.",
                "Success",
                "skill-gap.html",
                category: "Assessment",
                senderUserId: sp.UserId);

            // Notify any Mentor connected via an Accepted mentorship
            var acceptedMentorUserIds = await _db.MentorshipRequests
                .Include(r => r.MentorProfile)
                .Where(r => r.StudentProfileId == sp.Id && r.Status == "Accepted")
                .Select(r => r.MentorProfile.UserId)
                .Distinct()
                .ToListAsync();

            foreach (var mUid in acceptedMentorUserIds)
            {
                await _notifications.CreateAsync(
                    mUid,
                    $"Mentee Completed Assessment ({pct}%)",
                    $"{sp.User.FullName} completed '{assessment.Title}' with {pct}%. Skill gap report updated.",
                    "Info",
                    "mentor-dashboard.html#workplans",
                    category: "Assessment",
                    priority: "High",
                    senderUserId: sp.UserId);
            }

            return Ok(new
            {
                success = true,
                attemptId = attempt.Id,
                correctCount,
                totalQuestions,
                percentageScore = pct
            });
        }
    }

    public class SubmittedAnswerDto
    {
        public int QuestionId { get; set; }
        public int? SelectedOptionId { get; set; }
    }

    public class SubmitAssessmentApiDto
    {
        public int AssessmentId { get; set; }
        public int CorrectCount { get; set; }
        public int TotalQuestions { get; set; }
        public double PercentageScore { get; set; }
        public List<SubmittedAnswerDto>? Answers { get; set; }
    }

    [ApiController]
    [Route("api/mentors")]
    [Route("api/[controller]")]
    public class MentorsApiController : ControllerBase
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly NotificationService _notifications;
        private readonly SkillGapService _skillGapService;
        private readonly IDataProtectionProvider _dataProtection;

        public MentorsApiController(
            ApplicationDbContext db,
            UserManager<ApplicationUser> userManager,
            NotificationService notifications,
            SkillGapService skillGapService,
            IDataProtectionProvider dataProtection)
        {
            _db = db;
            _userManager = userManager;
            _notifications = notifications;
            _skillGapService = skillGapService;
            _dataProtection = dataProtection;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll() =>
            Ok(await _db.MentorProfiles
                .Include(m => m.User)
                .Where(m => m.IsApproved && m.IsAvailable)
                .OrderByDescending(m => m.Rating)
                .Select(m => new
                {
                    m.Id,
                    name = m.User.FullName,
                    email = m.User.Email,
                    company = m.Company ?? "Industry Partner",
                    jobTitle = m.JobTitle ?? "Senior Mentor",
                    experience = m.YearsOfExperience,
                    bio = m.Bio ?? "",
                    expertise = m.Expertise ?? "Career Guidance",
                    rating = m.Rating,
                    sessions = m.TotalSessions,
                    fee = m.YearsOfExperience >= 10 ? 799 : m.YearsOfExperience >= 8 ? 699 : 499
                })
                .ToListAsync());

        [HttpGet("my-bookings")]
        public async Task<IActionResult> GetMyBookings()
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized(new { success = false, message = "Login required." });

            var sp = await _db.StudentProfiles.FirstOrDefaultAsync(s => s.UserId == payload.UserId);
            if (sp == null) return Ok(new { success = true, bookings = Array.Empty<object>() });

            var reqs = await _db.MentorshipRequests
                .Include(r => r.MentorProfile).ThenInclude(m => m.User)
                .Where(r => r.StudentProfileId == sp.Id)
                .OrderByDescending(r => r.RequestedAt)
                .ToListAsync();

            var txByReq = await _db.PaymentTransactions
                .Where(p => p.StudentUserId == payload.UserId)
                .ToListAsync();

            var reqIds = reqs.Select(r => r.Id).ToList();
            var convByReq = await _db.MentorshipConversations
                .Where(c => reqIds.Contains(c.MentorshipRequestId))
                .ToDictionaryAsync(c => c.MentorshipRequestId, c => c.Id);

            var result = reqs.Select(r =>
            {
                var tx = txByReq.FirstOrDefault(p => p.MentorshipRequestId == r.Id);
                return new
                {
                    id = r.Id,
                    conversationId = convByReq.TryGetValue(r.Id, out var cid) ? (int?)cid : null,
                    mentorName = r.MentorProfile.User.FullName,
                    mentorCompany = r.MentorProfile.Company ?? "Industry Mentor",
                    sessionType = tx?.SessionType ?? r.AreasOfHelp ?? "Career Guidance",
                    targetCareerTitle = r.TargetCareerTitle ?? "Career Guidance",
                    preferredDate = r.PreferredDate ?? tx?.PreferredDate ?? r.RequestedAt.AddDays(2).ToString("yyyy-MM-dd"),
                    preferredTime = r.PreferredTime ?? tx?.PreferredTime ?? "04:00 PM",
                    amountInr = tx?.AmountInr ?? 0,
                    paymentId = tx?.PaymentId ?? (tx == null ? "Direct Request" : "pay_test_demo"),
                    paymentStatus = tx?.Status ?? "Free Request",
                    status = r.Status,
                    mentorResponse = r.MentorResponse,
                    requestedAt = r.RequestedAt.ToString("MMM dd, yyyy HH:mm")
                };
            });

            return Ok(new { success = true, bookings = result });
        }

        [HttpPost("request")]
        public async Task<IActionResult> CreateDirectRequest([FromBody] DirectMentorshipRequestDto dto)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized(new { success = false, message = "Sign in as Student to send a mentorship request." });

            var sp = await _db.StudentProfiles
                .Include(s => s.User)
                .Include(s => s.TargetCareerRole)
                .FirstOrDefaultAsync(s => s.UserId == payload.UserId);
            if (sp == null) return NotFound(new { success = false, message = "Student profile not found." });

            var mentor = await _db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.Id == dto.MentorProfileId && m.IsApproved);
            if (mentor == null) return NotFound(new { success = false, message = "Mentor not found or not yet approved." });

            bool duplicatePending = await _db.MentorshipRequests.AnyAsync(r =>
                r.StudentProfileId == sp.Id && r.MentorProfileId == mentor.Id && r.Status == "Pending");
            if (duplicatePending)
                return BadRequest(new { success = false, message = $"You already have a pending request with {mentor.User.FullName}." });

            var req = new MentorshipRequest
            {
                StudentProfileId = sp.Id,
                MentorProfileId = mentor.Id,
                TargetCareerTitle = string.IsNullOrWhiteSpace(dto.TargetCareerTitle) ? (sp.TargetCareerRole?.Title ?? "Full Stack Developer") : dto.TargetCareerTitle.Trim(),
                AreasOfHelp = string.IsNullOrWhiteSpace(dto.SkillsNeeded) ? dto.Reason : $"{dto.Reason} ({dto.SkillsNeeded})".Trim(),
                PreferredDate = dto.PreferredDate?.Trim(),
                PreferredTime = dto.PreferredTime?.Trim(),
                Message = string.IsNullOrWhiteSpace(dto.Message) ? dto.Reason : dto.Message.Trim(),
                Status = "Pending",
                RequestedAt = DateTime.UtcNow
            };
            _db.MentorshipRequests.Add(req);
            await _db.SaveChangesAsync();

            await _notifications.CreateAsync(
                mentor.UserId,
                $"New Mentorship Request: {req.TargetCareerTitle}",
                $"{sp.User.FullName} requested career counselling ({req.AreasOfHelp}). Slot: {req.PreferredDate} {req.PreferredTime}.",
                "Info",
                "mentor-dashboard.html#requests",
                category: "Mentorship",
                priority: "High",
                senderUserId: sp.UserId,
                relatedEntityType: "MentorshipRequest",
                relatedEntityId: req.Id);

            return Ok(new { success = true, message = $"Mentorship request sent to {mentor.User.FullName}! They have been notified.", requestId = req.Id });
        }

        [HttpPost("requests/{id}/cancel")]
        public async Task<IActionResult> CancelRequest(int id)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized();

            var sp = await _db.StudentProfiles.Include(s => s.User).FirstOrDefaultAsync(s => s.UserId == payload.UserId);
            if (sp == null) return NotFound();

            var req = await _db.MentorshipRequests.Include(r => r.MentorProfile).FirstOrDefaultAsync(r => r.Id == id && r.StudentProfileId == sp.Id);
            if (req == null) return NotFound();
            if (req.Status != "Pending") return BadRequest(new { success = false, message = "Only pending requests can be cancelled." });

            req.Status = "Cancelled";
            req.RespondedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            await _notifications.CreateAsync(
                req.MentorProfile.UserId,
                "Mentorship Request Cancelled",
                $"{sp.User.FullName} cancelled their pending mentorship request.",
                "Warning",
                "mentor-dashboard.html#requests",
                category: "Mentorship",
                senderUserId: sp.UserId);

            return Ok(new { success = true, message = "Request cancelled." });
        }

        [HttpGet("dashboard")]
        public async Task<IActionResult> GetMentorDashboard()
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null || (payload.Role != "Mentor" && payload.Role != "Counsellor"))
                return Unauthorized(new { success = false, message = "Mentor login required." });

            var mentor = await _db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.UserId == payload.UserId);
            if (mentor == null) return NotFound(new { success = false, message = "Mentor profile not found." });

            var allReqs = await _db.MentorshipRequests
                .Include(r => r.StudentProfile).ThenInclude(s => s.User)
                .Include(r => r.StudentProfile).ThenInclude(s => s.TargetCareerRole)
                .Include(r => r.StudentProfile).ThenInclude(s => s.SkillGaps).ThenInclude(g => g.Skill)
                .Include(r => r.StudentProfile).ThenInclude(s => s.AssessmentAttempts)
                .Where(r => r.MentorProfileId == mentor.Id)
                .OrderByDescending(r => r.RequestedAt)
                .ToListAsync();

            var reqIds = allReqs.Select(r => (int?)r.Id).ToList();
            var rawReqIds = allReqs.Select(r => r.Id).ToList();
            var payments = await _db.PaymentTransactions
                .Where(p => reqIds.Contains(p.MentorshipRequestId))
                .ToListAsync();
            var convMap = await _db.MentorshipConversations
                .Where(c => rawReqIds.Contains(c.MentorshipRequestId))
                .ToDictionaryAsync(c => c.MentorshipRequestId, c => c.Id);

            var pending = allReqs.Where(r => r.Status == "Pending").Select(r =>
            {
                var tx = payments.FirstOrDefault(p => p.MentorshipRequestId == r.Id);
                return new
                {
                    id = r.Id,
                    studentProfileId = r.StudentProfileId,
                    studentName = r.StudentProfile.User.FullName,
                    studentEmail = r.StudentProfile.User.Email,
                    university = r.StudentProfile.University ?? "Partner University",
                    goal = r.TargetCareerTitle ?? r.StudentProfile.TargetCareerRole?.Title ?? "Software Engineer",
                    type = tx?.SessionType ?? r.AreasOfHelp ?? "Career Guidance",
                    message = r.Message ?? "Mentorship session requested.",
                    preferredDate = r.PreferredDate ?? tx?.PreferredDate ?? r.RequestedAt.AddDays(1).ToString("yyyy-MM-dd"),
                    preferredTime = r.PreferredTime ?? tx?.PreferredTime ?? "04:00 PM",
                    amountInr = tx?.AmountInr ?? 0,
                    paymentId = tx?.PaymentId ?? (tx == null ? "Direct Request" : "pay_test_verified"),
                    topGaps = r.StudentProfile.SkillGaps.Where(g => g.GapSize > 0).OrderByDescending(g => g.GapSize).Take(4)
                        .Select(g => new { skill = g.Skill.Name, g.GapSize, g.GapCategory }),
                    assessmentsTaken = r.StudentProfile.AssessmentAttempts.Count(a => a.IsCompleted),
                    date = r.RequestedAt.ToString("MMM dd, yyyy")
                };
            }).ToList();

            var sessions = await _db.MentorSessions
                .Include(s => s.MentorshipRequest).ThenInclude(r => r.StudentProfile).ThenInclude(st => st.User)
                .Where(s => s.MentorProfileId == mentor.Id)
                .OrderByDescending(s => s.ScheduledAt)
                .ToListAsync();

            var scheduled = sessions.Where(s => s.Status == "Scheduled").Select(s => new
            {
                id = s.Id,
                studentName = s.MentorshipRequest.StudentProfile.User.FullName,
                type = s.Topic ?? "Career Guidance",
                date = s.ScheduledAt.ToString("MMM dd, yyyy"),
                time = s.ScheduledAt.ToString("hh:mm tt"),
                duration = $"{s.DurationMinutes} min",
                meetingLink = s.MeetingLink
            }).ToList();

            var completed = sessions.Where(s => s.Status == "Completed").Select(s => new
            {
                id = s.Id,
                studentName = s.MentorshipRequest.StudentProfile.User.FullName,
                type = s.Topic ?? "Career Guidance",
                date = s.ScheduledAt.ToString("MMM dd, yyyy"),
                duration = $"{s.DurationMinutes} min"
            }).ToList();

            var acceptedDistinct = allReqs.Where(r => r.Status == "Accepted")
                .GroupBy(r => r.StudentProfileId)
                .Select(g => g.First())
                .ToList();

            var students = new List<object>();
            foreach (var r in acceptedDistinct)
            {
                int careerId = r.StudentProfile.TargetCareerRoleId ?? 1;
                int realReadiness = await _skillGapService.GetCareerReadinessScoreAsync(r.StudentProfileId, careerId);
                students.Add(new
                {
                    studentProfileId = r.StudentProfileId,
                    conversationId = convMap.TryGetValue(r.Id, out var cid) ? (int?)cid : null,
                    name = r.StudentProfile.User.FullName,
                    email = r.StudentProfile.User.Email,
                    goal = r.TargetCareerTitle ?? r.StudentProfile.TargetCareerRole?.Title ?? "Full Stack Developer",
                    readiness = realReadiness,
                    lastSession = r.RespondedAt?.ToString("MMM dd, yyyy") ?? r.RequestedAt.ToString("MMM dd, yyyy"),
                    progress = realReadiness >= 75 ? "On Track" : realReadiness >= 45 ? "Developing" : "Needs Attention"
                });
            }

            return Ok(new
            {
                success = true,
                isApproved = mentor.IsApproved,
                stats = new
                {
                    activeStudents = students.Count,
                    totalSessions = mentor.TotalSessions,
                    pendingCount = pending.Count,
                    rating = mentor.Rating,
                    earningsInr = payments.Where(p => p.Status == "Paid").Sum(p => p.AmountInr)
                },
                pendingRequests = pending,
                scheduledSessions = scheduled,
                completedSessions = completed,
                students
            });
        }

        [HttpPost("requests/{id}/respond")]
        public async Task<IActionResult> RespondToRequest(int id, [FromBody] RespondRequestDto dto)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null || (payload.Role != "Mentor" && payload.Role != "Counsellor"))
                return Unauthorized(new { success = false, message = "Mentor login required." });

            var mentor = await _db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.UserId == payload.UserId);
            if (mentor == null) return NotFound();

            var req = await _db.MentorshipRequests
                .Include(r => r.StudentProfile).ThenInclude(s => s.User)
                .FirstOrDefaultAsync(r => r.Id == id && r.MentorProfileId == mentor.Id);
            if (req == null) return NotFound(new { success = false, message = "Request not found." });

            bool accept = string.Equals(dto?.Action, "accept", StringComparison.OrdinalIgnoreCase);
            req.Status = accept ? "Accepted" : "Rejected";
            req.RespondedAt = DateTime.UtcNow;
            req.MentorResponse = dto?.Response;

            int? conversationId = null;
            if (accept)
            {
                mentor.TotalSessions += 1;
                var session = new MentorSession
                {
                    MentorshipRequestId = req.Id,
                    MentorProfileId = mentor.Id,
                    Topic = req.AreasOfHelp ?? "Career Guidance",
                    ScheduledAt = DateTime.UtcNow.AddDays(1),
                    DurationMinutes = 45,
                    Status = "Scheduled",
                    MeetingLink = $"https://meet.careerpath.edu/session-{req.Id}"
                };
                _db.MentorSessions.Add(session);

                var conv = await _db.MentorshipConversations.FirstOrDefaultAsync(c => c.MentorshipRequestId == req.Id);
                if (conv == null)
                {
                    conv = new MentorshipConversation
                    {
                        MentorshipRequestId = req.Id,
                        StudentProfileId = req.StudentProfileId,
                        MentorProfileId = mentor.Id,
                        Status = "Active",
                        CreatedAt = DateTime.UtcNow
                    };
                    _db.MentorshipConversations.Add(conv);
                    await _db.SaveChangesAsync();

                    _db.ChatMessages.Add(new ChatMessage
                    {
                        ConversationId = conv.Id,
                        SenderUserId = mentor.UserId,
                        SenderRole = "Mentor",
                        MessageText = string.IsNullOrWhiteSpace(dto?.Response)
                            ? $"Hi {req.StudentProfile.User.FullName}! I accepted your mentorship request. You can message me here, propose session slots, and share your work plan tasks."
                            : dto.Response.Trim(),
                        MessageType = "Text",
                        CreatedAt = DateTime.UtcNow
                    });
                }
                conversationId = conv.Id;
            }

            await _db.SaveChangesAsync();

            // Notify student with direct link to Mentorship Workspace when accepted
            await _notifications.CreateAsync(
                req.StudentProfile.UserId,
                accept ? $"Mentorship Accepted by {mentor.User.FullName}" : $"Mentorship Declined by {mentor.User.FullName}",
                accept
                    ? $"Your {req.AreasOfHelp ?? "Career Guidance"} request was accepted. Your Mentorship Workspace & calendar are now open!"
                    : (string.IsNullOrWhiteSpace(req.MentorResponse) ? "Your mentorship request was declined. You can select another mentor." : $"Declined: {req.MentorResponse}"),
                accept ? "Success" : "Warning",
                accept && conversationId.HasValue ? $"mentorship-workspace.html?convId={conversationId.Value}" : "mentors.html",
                category: "Mentorship",
                priority: "High",
                senderUserId: mentor.UserId,
                relatedEntityType: "MentorshipRequest",
                relatedEntityId: req.Id);

            // Notify Admins
            var admins = await _userManager.GetUsersInRoleAsync("Admin");
            foreach (var adm in admins)
            {
                await _notifications.CreateAsync(
                    adm.Id,
                    $"Mentor {(accept ? "Accepted" : "Declined")} Booking",
                    $"{mentor.User.FullName} {(accept ? "accepted" : "declined")} mentorship session for {req.StudentProfile.User.FullName}.",
                    accept ? "Info" : "Warning",
                    "admin.html",
                    category: "Mentorship",
                    senderUserId: mentor.UserId);
            }

            return Ok(new { success = true, status = req.Status, conversationId });
        }

        [HttpGet("students/{studentProfileId}/assigned-resources")]
        public async Task<IActionResult> GetStudentAssignedResources(int studentProfileId)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null || (payload.Role != "Mentor" && payload.Role != "Counsellor"))
                return Unauthorized(new { success = false, message = "Mentor login required." });

            var mentor = await _db.MentorProfiles.FirstOrDefaultAsync(m => m.UserId == payload.UserId);
            if (mentor == null) return NotFound();

            bool isAuthorized = await _db.MentorshipRequests.AnyAsync(r =>
                r.MentorProfileId == mentor.Id && r.StudentProfileId == studentProfileId && (r.Status == "Accepted" || r.Status == "Pending"));
            if (!isAuthorized) return StatusCode(403, new { success = false, message = "Not authorized for this student." });

            var list = await _db.MentorResourceAssignments
                .Include(a => a.LearningResource)
                .Include(a => a.Skill)
                .Where(a => a.MentorProfileId == mentor.Id && a.StudentProfileId == studentProfileId)
                .OrderByDescending(a => a.AssignedAt)
                .Select(a => new
                {
                    a.Id,
                    resourceId = a.LearningResourceId,
                    title = a.LearningResource.Title,
                    provider = a.LearningResource.Provider,
                    resourceType = a.LearningResource.ResourceType,
                    pricingType = a.LearningResource.PricingType,
                    priceAmount = a.LearningResource.PriceAmount,
                    priceCurrency = a.LearningResource.PriceCurrency,
                    url = a.LearningResource.Url,
                    skillName = a.Skill != null ? a.Skill.Name : null,
                    a.MentorNote,
                    a.Status,
                    assignedAt = a.AssignedAt.ToString("MMM dd, yyyy")
                })
                .ToListAsync();

            return Ok(new { success = true, assignments = list });
        }

        [HttpPost("resources/assign")]
        public async Task<IActionResult> AssignResourceToStudent([FromBody] MentorAssignResourceDto dto)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null || (payload.Role != "Mentor" && payload.Role != "Counsellor"))
                return Unauthorized(new { success = false, message = "Mentor login required." });

            var mentor = await _db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.UserId == payload.UserId);
            if (mentor == null) return NotFound();

            var sp = await _db.StudentProfiles.Include(s => s.User).FirstOrDefaultAsync(s => s.Id == dto.StudentProfileId);
            if (sp == null) return NotFound(new { success = false, message = "Student not found." });

            bool isAuthorized = await _db.MentorshipRequests.AnyAsync(r =>
                r.MentorProfileId == mentor.Id && r.StudentProfileId == sp.Id && (r.Status == "Accepted" || r.Status == "Pending"));
            if (!isAuthorized) return StatusCode(403, new { success = false, message = "You can only assign resources to connected students." });

            LearningResource? resource = null;
            if (dto.ExistingResourceId.HasValue && dto.ExistingResourceId.Value > 0)
            {
                resource = await _db.LearningResources.FindAsync(dto.ExistingResourceId.Value);
            }

            if (resource == null)
            {
                if (string.IsNullOrWhiteSpace(dto.Title))
                    return BadRequest(new { success = false, message = "Course/Resource title is required." });

                var validPricing = new[] { "Free", "Paid", "Freemium", "Free Audit", "Subscription Required", "Price Not Verified" };
                string pricing = !string.IsNullOrWhiteSpace(dto.PricingType) && validPricing.Contains(dto.PricingType)
                    ? dto.PricingType
                    : "Price Not Verified";

                resource = new LearningResource
                {
                    Title = dto.Title.Trim(),
                    Description = string.IsNullOrWhiteSpace(dto.Description) ? $"Recommended by Mentor {mentor.User.FullName}" : dto.Description.Trim(),
                    Provider = string.IsNullOrWhiteSpace(dto.Provider) ? "Official Provider" : dto.Provider.Trim(),
                    ResourceType = string.IsNullOrWhiteSpace(dto.ResourceType) ? "Course" : dto.ResourceType.Trim(),
                    Difficulty = string.IsNullOrWhiteSpace(dto.Difficulty) ? "Intermediate" : dto.Difficulty.Trim(),
                    EstimatedHours = dto.EstimatedHours > 0 ? dto.EstimatedHours : 10,
                    Url = string.IsNullOrWhiteSpace(dto.Url) ? "https://roadmap.sh" : dto.Url.Trim(),
                    PricingType = pricing,
                    IsFree = pricing == "Free",
                    PriceAmount = pricing == "Free" ? null : dto.PriceAmount,
                    PriceCurrency = string.IsNullOrWhiteSpace(dto.PriceCurrency) ? "INR" : dto.PriceCurrency.Trim().ToUpperInvariant(),
                    HasCertificate = dto.HasCertificate,
                    Language = string.IsNullOrWhiteSpace(dto.Language) ? "English" : dto.Language.Trim(),
                    Category = dto.Category ?? "Mentor Recommended",
                    TargetCareerRoleId = sp.TargetCareerRoleId,
                    AddedByUserId = payload.UserId,
                    AddedByRole = "Mentor",
                    LastVerifiedAt = pricing == "Price Not Verified" ? null : DateTime.UtcNow,
                    IsActive = true
                };
                _db.LearningResources.Add(resource);
                await _db.SaveChangesAsync();

                if (dto.SkillId.HasValue && dto.SkillId.Value > 0)
                {
                    bool skillExists = await _db.Skills.AnyAsync(s => s.Id == dto.SkillId.Value);
                    if (skillExists)
                    {
                        _db.ResourceSkillMappings.Add(new ResourceSkillMapping { LearningResourceId = resource.Id, SkillId = dto.SkillId.Value });
                        await _db.SaveChangesAsync();
                    }
                }
            }

            var assignment = new MentorResourceAssignment
            {
                MentorProfileId = mentor.Id,
                StudentProfileId = sp.Id,
                LearningResourceId = resource.Id,
                SkillId = dto.SkillId > 0 ? dto.SkillId : null,
                MentorNote = dto.MentorNote?.Trim(),
                Status = "Assigned",
                AssignedAt = DateTime.UtcNow
            };
            _db.MentorResourceAssignments.Add(assignment);
            await _db.SaveChangesAsync();

            await _notifications.CreateAsync(
                sp.UserId,
                $"Course Assigned by Mentor: {resource.Title}",
                $"{mentor.User.FullName} recommended '{resource.Title}' ({resource.PricingType}). Check Courses in your portal.",
                "Info",
                "resources.html",
                category: "Learning",
                priority: "High",
                senderUserId: payload.UserId,
                relatedEntityType: "LearningResource",
                relatedEntityId: resource.Id);
            await _notifications.BroadcastCatalogUpdateAsync("resources");

            return Ok(new { success = true, assignmentId = assignment.Id, resourceId = resource.Id, message = $"Assigned '{resource.Title}' ({resource.PricingType}) to {sp.User.FullName}." });
        }

        [HttpPost("students/{studentProfileId}/verify-skill")]
        public async Task<IActionResult> VerifyStudentSkill(int studentProfileId, [FromBody] MentorVerifySkillDto dto)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null || (payload.Role != "Mentor" && payload.Role != "Counsellor"))
                return Unauthorized(new { success = false, message = "Mentor login required." });

            var mentor = await _db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.UserId == payload.UserId);
            if (mentor == null) return NotFound();

            var sp = await _db.StudentProfiles.Include(s => s.User).FirstOrDefaultAsync(s => s.Id == studentProfileId);
            if (sp == null) return NotFound(new { success = false, message = "Student not found." });

            bool isAuthorized = await _db.MentorshipRequests.AnyAsync(r =>
                r.MentorProfileId == mentor.Id && r.StudentProfileId == sp.Id && (r.Status == "Accepted" || r.Status == "Pending"));
            if (!isAuthorized) return StatusCode(403, new { success = false, message = "Not authorized for this student." });

            var skill = await _db.Skills.FindAsync(dto.SkillId);
            if (skill == null) return NotFound(new { success = false, message = "Skill not found." });

            int score = dto.ScorePercent.HasValue
                ? Math.Clamp(dto.ScorePercent.Value, 0, 100)
                : Math.Clamp(dto.ProficiencyLevel, 0, 5) switch { 0 => 0, 1 => 20, 2 => 40, 3 => 60, 4 => 80, _ => 95 };

            var existing = await _db.StudentSkillScores.FirstOrDefaultAsync(s => s.StudentProfileId == sp.Id && s.SkillId == skill.Id);
            if (existing == null)
            {
                _db.StudentSkillScores.Add(new StudentSkillScore
                {
                    StudentProfileId = sp.Id,
                    SkillId = skill.Id,
                    Score = score,
                    EvidenceSource = "MentorVerified",
                    VerificationNote = dto.Note?.Trim() ?? $"Verified by {mentor.User.FullName}",
                    LastUpdated = DateTime.UtcNow
                });
            }
            else
            {
                existing.Score = score;
                existing.EvidenceSource = "MentorVerified";
                existing.VerificationNote = dto.Note?.Trim() ?? $"Verified by {mentor.User.FullName}";
                existing.LastUpdated = DateTime.UtcNow;
            }
            await _db.SaveChangesAsync();

            int readiness = 0;
            if (sp.TargetCareerRoleId.HasValue)
            {
                await _skillGapService.CalculateAndSaveGapsAsync(sp.Id, sp.TargetCareerRoleId.Value);
                readiness = await _skillGapService.GetCareerReadinessScoreAsync(sp.Id, sp.TargetCareerRoleId.Value);
            }

            int lvl = SkillGapService.ToLevel5(score);
            await _notifications.CreateAsync(
                sp.UserId,
                $"Skill Verified: {skill.Name} (Level {lvl}/5)",
                $"{mentor.User.FullName} verified your {skill.Name} proficiency at Level {lvl}/5 ({SkillGapService.GetLevelName(lvl)}). Readiness is now {readiness}%.",
                "Success",
                "skill-gap.html",
                category: "Feedback",
                priority: "High",
                senderUserId: payload.UserId);

            return Ok(new { success = true, skillName = skill.Name, score, proficiencyLevel = lvl, readinessScore = readiness, message = $"{skill.Name} verified at Level {lvl}/5 ({score}%)." });
        }
    }

    public class MentorAssignResourceDto
    {
        public int StudentProfileId { get; set; }
        public int? ExistingResourceId { get; set; }
        public int? SkillId { get; set; }
        public string? Title { get; set; }
        public string? Description { get; set; }
        public string? Provider { get; set; }
        public string? ResourceType { get; set; }
        public string? Difficulty { get; set; }
        public int EstimatedHours { get; set; } = 10;
        public string? Url { get; set; }
        public string? PricingType { get; set; }
        public decimal? PriceAmount { get; set; }
        public string? PriceCurrency { get; set; }
        public bool? HasCertificate { get; set; }
        public string? Language { get; set; }
        public string? Category { get; set; }
        public string? MentorNote { get; set; }
    }

    public class MentorVerifySkillDto
    {
        public int SkillId { get; set; }
        public int ProficiencyLevel { get; set; } = 4;
        public int? ScorePercent { get; set; }
        public string? Note { get; set; }
    }

    public class DirectMentorshipRequestDto
    {
        public int MentorProfileId { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string? TargetCareerTitle { get; set; }
        public string? SkillsNeeded { get; set; }
        public string? PreferredDate { get; set; }
        public string? PreferredTime { get; set; }
        public string? Message { get; set; }
    }

    public class RespondRequestDto
    {
        public string Action { get; set; } = "accept";
        public string? Response { get; set; }
    }

    public static class ApiTokenHelper
    {
        private const string Purpose = "CareerAI.ApiAuth.v1";

        public static string CreateToken(IDataProtectionProvider provider, string userId, string role)
        {
            var payload = JsonSerializer.Serialize(new ApiTokenPayload
            {
                UserId = userId,
                Role = role,
                ExpiresUtc = DateTime.UtcNow.AddDays(7)
            });
            return provider.CreateProtector(Purpose).Protect(payload);
        }

        public static ApiTokenPayload? ValidateToken(IDataProtectionProvider provider, string? authHeader)
        {
            if (string.IsNullOrWhiteSpace(authHeader) || !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                return null;

            var rawToken = authHeader["Bearer ".Length..].Trim();
            if (string.IsNullOrEmpty(rawToken)) return null;

            try
            {
                var json = provider.CreateProtector(Purpose).Unprotect(rawToken);
                var payload = JsonSerializer.Deserialize<ApiTokenPayload>(json);
                if (payload == null || payload.ExpiresUtc < DateTime.UtcNow)
                    return null;
                return payload;
            }
            catch
            {
                return null;
            }
        }
    }

    public class ApiTokenPayload
    {
        public string UserId { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public DateTime ExpiresUtc { get; set; }
    }

    [ApiController]
    [Route("api/auth")]
    public class AuthApiController : ControllerBase
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly ApplicationDbContext _db;
        private readonly AuditService _auditService;
        private readonly NotificationService _notifications;
        private readonly IDataProtectionProvider _dataProtection;

        public AuthApiController(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            RoleManager<IdentityRole> roleManager,
            ApplicationDbContext db,
            AuditService auditService,
            NotificationService notifications,
            IDataProtectionProvider dataProtection)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _roleManager = roleManager;
            _db = db;
            _auditService = auditService;
            _notifications = notifications;
            _dataProtection = dataProtection;
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginApiRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Email) || string.IsNullOrWhiteSpace(request?.Password))
                return BadRequest(new { success = false, message = "Email and password are required." });

            var email = request.Email.Trim();
            var user = await _userManager.FindByEmailAsync(email);
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString();

            if (user == null || !user.IsActive || !await _userManager.CheckPasswordAsync(user, request.Password))
            {
                await _auditService.LogAsync(user?.Id, email, "ApiLoginFailed", "Security", ip, "Invalid credentials or inactive account", false);
                return Unauthorized(new { success = false, message = "Invalid email or password." });
            }

            var roles = await _userManager.GetRolesAsync(user);
            string primaryRole = roles.Contains("Admin") ? "Admin"
                : (roles.Contains("Mentor") || roles.Contains("Counsellor")) ? "Mentor"
                : "Student";

            string? targetCareer = null;
            int? targetCareerId = null;
            bool isApproved = true;

            if (primaryRole == "Student")
            {
                var sp = await _db.StudentProfiles
                    .Include(s => s.TargetCareerRole)
                    .FirstOrDefaultAsync(s => s.UserId == user.Id);
                targetCareer = sp?.TargetCareerRole?.Title ?? "Full Stack Developer";
                targetCareerId = sp?.TargetCareerRoleId ?? 1;
            }
            else if (primaryRole == "Mentor")
            {
                var mp = await _db.MentorProfiles.FirstOrDefaultAsync(m => m.UserId == user.Id);
                isApproved = mp?.IsApproved ?? false;
                targetCareer = "Mentor / Counsellor";
            }
            else if (primaryRole == "Admin")
            {
                targetCareer = "Platform Administrator";
            }

            await _signInManager.SignInAsync(user, isPersistent: false);
            await _auditService.LogAsync(user.Id, user.Email, "ApiLoginSuccess", "Security", ip, $"Signed in as {primaryRole}");

            var token = ApiTokenHelper.CreateToken(_dataProtection, user.Id, primaryRole);

            return Ok(new
            {
                success = true,
                user = new
                {
                    id = user.Id,
                    name = user.FullName,
                    email = user.Email,
                    role = primaryRole,
                    targetCareer,
                    targetCareerId,
                    isApproved,
                    token
                }
            });
        }

        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterApiRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Email) || string.IsNullOrWhiteSpace(request?.Password))
                return BadRequest(new { success = false, message = "Email and password are required." });

            var email = request.Email.Trim();
            if (await _userManager.FindByEmailAsync(email) != null)
                return BadRequest(new { success = false, message = "An account with this email already exists." });

            var fullName = $"{request.FirstName?.Trim()} {request.LastName?.Trim()}".Trim();
            if (string.IsNullOrEmpty(fullName))
                fullName = request.FullName?.Trim() ?? "New User";

            // Only Student or Mentor allowed via public self-registration
            string role = string.Equals(request.Role, "Mentor", StringComparison.OrdinalIgnoreCase) ? "Mentor" : "Student";

            var user = new ApplicationUser
            {
                FullName = fullName,
                UserName = email,
                Email = email,
                PhoneNumber = request.Phone,
                EmailConfirmed = true,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            var createResult = await _userManager.CreateAsync(user, request.Password);
            if (!createResult.Succeeded)
            {
                var errMsg = string.Join(" ", createResult.Errors.Select(e => e.Description));
                return BadRequest(new { success = false, message = errMsg });
            }

            foreach (var r in new[] { "Student", "Mentor", "Admin" })
            {
                if (!await _roleManager.RoleExistsAsync(r))
                    await _roleManager.CreateAsync(new IdentityRole(r));
            }
            await _userManager.AddToRoleAsync(user, role);

            if (role == "Student")
            {
                _db.StudentProfiles.Add(new StudentProfile
                {
                    UserId = user.Id,
                    University = request.Institution,
                    Branch = request.Stream,
                    Degree = request.StudyYear,
                    TargetCareerRoleId = 1,
                    LastActiveAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });
            }
            else
            {
                int expYears = 2;
                if (!string.IsNullOrWhiteSpace(request.Experience))
                {
                    var digits = new string(request.Experience.TakeWhile(char.IsDigit).ToArray());
                    if (int.TryParse(digits, out int parsed)) expYears = parsed;
                }

                _db.MentorProfiles.Add(new MentorProfile
                {
                    UserId = user.Id,
                    JobTitle = request.Designation,
                    Company = request.Company,
                    YearsOfExperience = expYears,
                    LinkedIn = request.LinkedIn,
                    Expertise = "Career Guidance, Mentoring",
                    IsApproved = false,
                    IsAvailable = true,
                    UpdatedAt = DateTime.UtcNow
                });
            }

            await _db.SaveChangesAsync();
            await _auditService.LogAsync(user.Id, user.Email, "ApiUserRegistered", "Security",
                HttpContext.Connection.RemoteIpAddress?.ToString(), $"Registered new {role}");

            // Notify Admins about new Student/Mentor registration
            var admins = await _userManager.GetUsersInRoleAsync("Admin");
            foreach (var adm in admins)
            {
                await _notifications.CreateAsync(
                    adm.Id,
                    role == "Mentor" ? $"New Mentor Application: {user.FullName}" : $"New Student Registered: {user.FullName}",
                    role == "Mentor"
                        ? $"{user.FullName} ({user.Email}) applied as a Mentor and is awaiting approval."
                        : $"{user.FullName} ({user.Email}) created a Student account.",
                    role == "Mentor" ? "Warning" : "Info",
                    "admin.html");
            }

            return Ok(new
            {
                success = true,
                message = role == "Mentor"
                    ? "Mentor account created! An administrator can review and approve your profile."
                    : "Student account created successfully! Please sign in.",
                user = new
                {
                    id = user.Id,
                    name = user.FullName,
                    email = user.Email,
                    role
                }
            });
        }
    }

    public class LoginApiRequest
    {
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    public class RegisterApiRequest
    {
        public string? FirstName { get; set; }
        public string? LastName { get; set; }
        public string? FullName { get; set; }
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string Role { get; set; } = "Student";
        public string? Phone { get; set; }
        public string? Institution { get; set; }
        public string? StudyYear { get; set; }
        public string? Stream { get; set; }
        public string? Designation { get; set; }
        public string? Company { get; set; }
        public string? Experience { get; set; }
        public string? LinkedIn { get; set; }
    }

    [ApiController]
    [Route("api/admin")]
    public class AdminApiController : ControllerBase
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly AuditService _auditService;
        private readonly NotificationService _notifications;
        private readonly IDataProtectionProvider _dataProtection;

        public AdminApiController(
            ApplicationDbContext db,
            UserManager<ApplicationUser> userManager,
            AuditService auditService,
            NotificationService notifications,
            IDataProtectionProvider dataProtection)
        {
            _db = db;
            _userManager = userManager;
            _auditService = auditService;
            _notifications = notifications;
            _dataProtection = dataProtection;
        }

        private async Task<ApplicationUser?> AuthorizeAdminAsync()
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null || payload.Role != "Admin") return null;

            var adminUser = await _userManager.FindByIdAsync(payload.UserId);
            if (adminUser == null || !adminUser.IsActive) return null;

            return await _userManager.IsInRoleAsync(adminUser, "Admin") ? adminUser : null;
        }

        [HttpGet("overview")]
        public async Task<IActionResult> GetOverview()
        {
            var admin = await AuthorizeAdminAsync();
            if (admin == null) return Unauthorized(new { success = false, message = "Admin authorization required." });

            var totalStudents = await _db.StudentProfiles.CountAsync();
            var totalMentors = await _db.MentorProfiles.CountAsync(m => m.IsApproved);
            var totalAssessments = await _db.AssessmentAttempts.CountAsync(a => a.IsCompleted);
            var pendingApprovals = await _db.MentorProfiles.CountAsync(m => !m.IsApproved);
            var totalRevenue = await _db.PaymentTransactions.Where(p => p.Status == "Paid").SumAsync(p => (int?)p.AmountInr) ?? 0;
            var totalBookings = await _db.MentorshipRequests.CountAsync();

            var pendingMentors = await _db.MentorProfiles
                .Include(m => m.User)
                .Where(m => !m.IsApproved)
                .OrderByDescending(m => m.UpdatedAt)
                .Select(m => new
                {
                    id = m.Id,
                    name = m.User.FullName,
                    email = m.User.Email,
                    designation = m.JobTitle ?? "Industry Mentor",
                    company = m.Company ?? "Independent",
                    expertise = m.Expertise ?? "Career Guidance",
                    appliedAt = m.User.CreatedAt.ToString("MMM dd, yyyy")
                })
                .ToListAsync();

            var allUsers = await _userManager.Users
                .OrderByDescending(u => u.CreatedAt)
                .ToListAsync();

            var userRows = new List<object>();
            foreach (var u in allUsers)
            {
                var roles = await _userManager.GetRolesAsync(u);
                var role = roles.FirstOrDefault() ?? "Student";
                userRows.Add(new
                {
                    id = u.Id,
                    name = u.FullName,
                    email = u.Email,
                    role,
                    status = u.IsActive ? "Active" : "Suspended",
                    isActive = u.IsActive,
                    joined = u.CreatedAt.ToString("MMM dd, yyyy")
                });
            }

            var payments = await _db.PaymentTransactions
                .OrderByDescending(p => p.CreatedAt)
                .Take(30)
                .Select(p => new
                {
                    p.Id,
                    p.OrderId,
                    p.PaymentId,
                    p.StudentName,
                    p.MentorName,
                    p.SessionType,
                    p.AmountInr,
                    p.Gateway,
                    p.PaymentMethod,
                    p.Status,
                    createdAt = p.CreatedAt.ToString("MMM dd, HH:mm")
                })
                .ToListAsync();

            var mentorshipRequests = await _db.MentorshipRequests
                .Include(r => r.StudentProfile).ThenInclude(s => s.User)
                .Include(r => r.MentorProfile).ThenInclude(m => m.User)
                .OrderByDescending(r => r.RequestedAt)
                .Take(30)
                .Select(r => new
                {
                    r.Id,
                    studentName = r.StudentProfile.User.FullName,
                    mentorName = r.MentorProfile.User.FullName,
                    topic = r.AreasOfHelp ?? "Career Guidance",
                    r.Status,
                    requestedAt = r.RequestedAt.ToString("MMM dd, HH:mm")
                })
                .ToListAsync();

            var systemNotifications = await _db.Notifications
                .Include(n => n.User)
                .OrderByDescending(n => n.CreatedAt)
                .Take(30)
                .Select(n => new
                {
                    n.Id,
                    recipient = n.User.FullName,
                    recipientEmail = n.User.Email,
                    n.Title,
                    n.Message,
                    n.Type,
                    n.IsRead,
                    createdAt = n.CreatedAt.ToString("MMM dd, HH:mm")
                })
                .ToListAsync();

            var logs = await _auditService.GetRecentLogsAsync(20);
            var templates = await _db.WorkPlanTemplates.OrderBy(t => t.Id).ToListAsync();
            var activeWorkPlans = await _db.WorkPlans.CountAsync(w => w.Status == "Active");
            var announcements = await _db.Announcements.Where(a => a.IsActive).OrderByDescending(a => a.CreatedAt)
                .Select(a => new { a.Id, a.Title, a.Audience, a.Body, date = a.CreatedAt.ToString("MMM dd, yyyy") })
                .ToListAsync();
            var approvedMentors = await _db.MentorProfiles
                .Include(m => m.User)
                .Where(m => m.IsApproved)
                .OrderByDescending(m => m.UpdatedAt)
                .Select(m => new
                {
                    m.Id,
                    name = m.User.FullName,
                    email = m.User.Email,
                    company = m.Company ?? "Industry Partner",
                    jobTitle = m.JobTitle ?? "Career Mentor",
                    experience = m.YearsOfExperience,
                    rating = m.Rating,
                    sessions = m.TotalSessions,
                    fee = m.YearsOfExperience >= 10 ? 799 : m.YearsOfExperience >= 8 ? 699 : 499
                })
                .ToListAsync();

            return Ok(new
            {
                success = true,
                stats = new
                {
                    totalStudents,
                    totalMentors,
                    totalAssessments,
                    pendingApprovals,
                    totalRevenue,
                    totalBookings,
                    activeWorkPlans
                },
                pendingMentors,
                approvedMentors,
                users = userRows,
                payments,
                mentorshipRequests,
                systemNotifications,
                workPlanTemplates = templates,
                announcements,
                skills = await _db.Skills.Where(s => s.IsActive).OrderBy(s => s.Name).Select(s => new { s.Id, s.Name, s.Category }).ToListAsync(),
                auditLogs = logs.Select(l => new
                {
                    l.Id,
                    l.UserEmail,
                    l.Action,
                    l.Category,
                    l.Details,
                    l.IsSuccess,
                    timestamp = l.Timestamp.ToString("MMM dd, HH:mm")
                })
            });
        }

        [HttpPost("skills")]
        public async Task<IActionResult> CreateSkill([FromBody] AdminCreateSkillDto dto)
        {
            var admin = await AuthorizeAdminAsync();
            if (admin == null) return Unauthorized(new { success = false, message = "Admin authorization required." });
            if (string.IsNullOrWhiteSpace(dto?.Name))
                return BadRequest(new { success = false, message = "Skill name is required." });

            var cleanName = dto.Name.Trim();
            var exists = await _db.Skills.FirstOrDefaultAsync(s => s.Name.ToLower() == cleanName.ToLower());
            if (exists != null)
                return BadRequest(new { success = false, message = $"Skill '{cleanName}' already exists." });

            var skill = new Skill
            {
                Name = cleanName,
                Category = string.IsNullOrWhiteSpace(dto.Category) ? "Technical" : dto.Category.Trim(),
                Description = dto.Description?.Trim() ?? "Industry competency skill",
                Icon = "fa-code",
                IsActive = true
            };
            _db.Skills.Add(skill);
            await _db.SaveChangesAsync();
            await _notifications.BroadcastCatalogUpdateAsync("skills");
            await _auditService.LogAsync(admin.Id, admin.Email, "CreateSkill", "Admin", HttpContext.Connection.RemoteIpAddress?.ToString(), $"Added skill {skill.Name}");

            return Ok(new { success = true, skill = new { skill.Id, skill.Name, skill.Category } });
        }

        [HttpPost("announcements")]
        public async Task<IActionResult> CreateAnnouncement([FromBody] CreateAnnouncementDto dto)
        {
            var admin = await AuthorizeAdminAsync();
            if (admin == null) return Unauthorized(new { success = false, message = "Admin authorization required." });
            if (string.IsNullOrWhiteSpace(dto?.Title) || string.IsNullOrWhiteSpace(dto?.Body))
                return BadRequest(new { success = false, message = "Title and body are required." });

            string aud = string.IsNullOrWhiteSpace(dto.Audience) ? "All Users" : dto.Audience.Trim();
            var item = new Announcement
            {
                Title = dto.Title.Trim(),
                Audience = aud,
                Body = dto.Body.Trim(),
                CreatedByUserId = admin.Id,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
            _db.Announcements.Add(item);
            await _db.SaveChangesAsync();

            var recipientIds = new List<string>();
            if (aud == "All Users" || aud == "Students Only")
                recipientIds.AddRange((await _userManager.GetUsersInRoleAsync("Student")).Select(u => u.Id));
            if (aud == "All Users" || aud == "Mentors Only")
                recipientIds.AddRange((await _userManager.GetUsersInRoleAsync("Mentor")).Select(u => u.Id));

            await _notifications.CreateForUsersAsync(
                recipientIds,
                $"Announcement: {item.Title}",
                item.Body,
                "Info",
                aud == "Mentors Only" ? "mentor-dashboard.html" : "dashboard.html",
                category: "System",
                priority: "High",
                senderUserId: admin.Id);

            await _auditService.LogAsync(admin.Id, admin.Email, "PublishAnnouncement", "Admin",
                HttpContext.Connection.RemoteIpAddress?.ToString(), $"Published '{item.Title}' for {aud}");

            return Ok(new { success = true, announcement = new { item.Id, item.Title, item.Audience, item.Body, date = item.CreatedAt.ToString("MMM dd, yyyy") } });
        }

        [HttpDelete("announcements/{id}")]
        public async Task<IActionResult> DeleteAnnouncement(int id)
        {
            var admin = await AuthorizeAdminAsync();
            if (admin == null) return Unauthorized();
            var item = await _db.Announcements.FindAsync(id);
            if (item == null) return NotFound();
            item.IsActive = false;
            await _db.SaveChangesAsync();
            return Ok(new { success = true });
        }

        [HttpPost("careers")]
        public async Task<IActionResult> CreateCareerRole([FromBody] AdminCreateCareerDto dto)
        {
            var admin = await AuthorizeAdminAsync();
            if (admin == null) return Unauthorized(new { success = false, message = "Admin authorization required." });
            if (string.IsNullOrWhiteSpace(dto?.Title))
                return BadRequest(new { success = false, message = "Career title is required." });

            var titleClean = dto.Title.Trim();
            if (await _db.CareerRoles.AnyAsync(c => c.Title.ToLower() == titleClean.ToLower()))
                return BadRequest(new { success = false, message = $"Career '{titleClean}' already exists." });

            var role = new CareerRole
            {
                Title = titleClean,
                Description = dto.Description?.Trim() ?? "Industry career role profile.",
                DemandLevel = string.IsNullOrWhiteSpace(dto.DemandLevel) ? "High" : dto.DemandLevel.Trim(),
                AverageSalary = string.IsNullOrWhiteSpace(dto.AverageSalary) ? "₹8-20 LPA" : dto.AverageSalary.Trim(),
                Icon = "fa-briefcase",
                IsActive = true
            };
            _db.CareerRoles.Add(role);
            await _db.SaveChangesAsync();

            // Map required skills into CareerSkillRequirements
            if (dto.RequiredSkills != null && dto.RequiredSkills.Any())
            {
                foreach (var req in dto.RequiredSkills)
                {
                    if (await _db.Skills.AnyAsync(s => s.Id == req.SkillId))
                    {
                        _db.CareerSkillRequirements.Add(new CareerSkillRequirement
                        {
                            CareerRoleId = role.Id,
                            SkillId = req.SkillId,
                            RequiredLevel = Math.Clamp(req.RequiredLevel > 0 ? req.RequiredLevel : 75, 20, 100),
                            Priority = string.IsNullOrWhiteSpace(req.Priority) ? "High" : req.Priority.Trim()
                        });
                    }
                }
            }
            else
            {
                var defaultSkills = await _db.Skills.Where(s => s.IsActive).Take(4).ToListAsync();
                foreach (var ds in defaultSkills)
                {
                    _db.CareerSkillRequirements.Add(new CareerSkillRequirement
                    {
                        CareerRoleId = role.Id,
                        SkillId = ds.Id,
                        RequiredLevel = 75,
                        Priority = "High"
                    });
                }
            }
            await _db.SaveChangesAsync();

            var studentIds = (await _userManager.GetUsersInRoleAsync("Student")).Select(u => u.Id);
            await _notifications.CreateForUsersAsync(studentIds, $"New Career Profile Added: {role.Title}", role.Description ?? "", "Info", "career-goal.html", category: "Career", senderUserId: admin.Id);
            await _notifications.BroadcastCatalogUpdateAsync("careers");

            return Ok(new { success = true, career = new { role.Id, role.Title, role.Description, role.DemandLevel, role.AverageSalary } });
        }

        [HttpPost("assessments")]
        public async Task<IActionResult> CreateAssessment([FromBody] AdminCreateAssessmentDto dto)
        {
            var admin = await AuthorizeAdminAsync();
            if (admin == null) return Unauthorized(new { success = false, message = "Admin authorization required." });
            if (string.IsNullOrWhiteSpace(dto?.Title))
                return BadRequest(new { success = false, message = "Assessment title is required." });

            var item = new Assessment
            {
                Title = dto.Title.Trim(),
                Category = string.IsNullOrWhiteSpace(dto.Category) ? "Technical" : dto.Category.Trim(),
                Difficulty = string.IsNullOrWhiteSpace(dto.Difficulty) ? "Intermediate" : dto.Difficulty.Trim(),
                DurationMinutes = dto.DurationMinutes > 0 ? dto.DurationMinutes : 25,
                Description = dto.Description?.Trim() ?? "Diagnostic assessment assigned by Admin.",
                IsActive = true
            };
            _db.Assessments.Add(item);
            await _db.SaveChangesAsync();

            var studentIds = (await _userManager.GetUsersInRoleAsync("Student")).Select(u => u.Id);
            await _notifications.CreateForUsersAsync(studentIds, $"New Assessment Assigned: {item.Title}", $"{item.Category} ({item.Difficulty}) diagnostic test is now open.", "Info", "assessments.html", category: "Assessment", priority: "High", senderUserId: admin.Id);

            return Ok(new { success = true, assessment = item });
        }

        [HttpPost("resources")]
        public async Task<IActionResult> CreateResource([FromBody] AdminCreateResourceDto dto)
        {
            var admin = await AuthorizeAdminAsync();
            if (admin == null) return Unauthorized(new { success = false, message = "Admin authorization required." });
            if (string.IsNullOrWhiteSpace(dto?.Title))
                return BadRequest(new { success = false, message = "Resource title is required." });

            var validPricing = new[] { "Free", "Paid", "Freemium", "Free Audit", "Subscription Required", "Price Not Verified" };
            string pricing = !string.IsNullOrWhiteSpace(dto.PricingType) && validPricing.Contains(dto.PricingType)
                ? dto.PricingType
                : (dto.IsFree ? "Free" : "Price Not Verified");

            var item = new LearningResource
            {
                Title = dto.Title.Trim(),
                Description = dto.Description?.Trim(),
                Provider = string.IsNullOrWhiteSpace(dto.Provider) ? "CareerPath Curated" : dto.Provider.Trim(),
                ResourceType = string.IsNullOrWhiteSpace(dto.ResourceType) ? "Course" : dto.ResourceType.Trim(),
                Difficulty = string.IsNullOrWhiteSpace(dto.Difficulty) ? "Intermediate" : dto.Difficulty.Trim(),
                EstimatedHours = dto.EstimatedHours > 0 ? dto.EstimatedHours : 15,
                Url = string.IsNullOrWhiteSpace(dto.Url) ? "https://roadmap.sh" : dto.Url.Trim(),
                PricingType = pricing,
                IsFree = pricing == "Free",
                PriceAmount = pricing == "Free" ? null : dto.PriceAmount,
                PriceCurrency = string.IsNullOrWhiteSpace(dto.PriceCurrency) ? "INR" : dto.PriceCurrency.Trim().ToUpperInvariant(),
                Category = dto.Category?.Trim(),
                HasCertificate = dto.HasCertificate,
                Language = string.IsNullOrWhiteSpace(dto.Language) ? "English" : dto.Language.Trim(),
                TargetCareerRoleId = dto.TargetCareerRoleId > 0 ? dto.TargetCareerRoleId : null,
                AddedByUserId = admin.Id,
                AddedByRole = "Admin",
                LastVerifiedAt = pricing == "Price Not Verified" ? null : DateTime.UtcNow,
                IsActive = true
            };
            _db.LearningResources.Add(item);
            await _db.SaveChangesAsync();

            if (dto.SkillId.HasValue && dto.SkillId.Value > 0 && await _db.Skills.AnyAsync(s => s.Id == dto.SkillId.Value))
            {
                _db.ResourceSkillMappings.Add(new ResourceSkillMapping { LearningResourceId = item.Id, SkillId = dto.SkillId.Value });
                await _db.SaveChangesAsync();
            }

            var studentIds = (await _userManager.GetUsersInRoleAsync("Student")).Select(u => u.Id);
            await _notifications.CreateForUsersAsync(studentIds, $"New Learning Resource: {item.Title}", $"{item.Provider} ({item.PricingType}, {item.EstimatedHours}h) added to the catalog.", "Info", "resources.html", category: "Learning", senderUserId: admin.Id);
            await _notifications.BroadcastCatalogUpdateAsync("resources");

            return Ok(new { success = true, resource = new { item.Id, item.Title, item.Provider, item.PricingType, item.IsFree, item.PriceAmount, item.PriceCurrency, item.EstimatedHours, item.Difficulty, item.Url } });
        }

        [HttpPut("resources/{id}")]
        public async Task<IActionResult> UpdateResource(int id, [FromBody] AdminCreateResourceDto dto)
        {
            var admin = await AuthorizeAdminAsync();
            if (admin == null) return Unauthorized(new { success = false, message = "Admin authorization required." });
            var item = await _db.LearningResources.FindAsync(id);
            if (item == null) return NotFound();

            if (!string.IsNullOrWhiteSpace(dto.Title)) item.Title = dto.Title.Trim();
            if (!string.IsNullOrWhiteSpace(dto.Provider)) item.Provider = dto.Provider.Trim();
            if (!string.IsNullOrWhiteSpace(dto.Url)) item.Url = dto.Url.Trim();
            var validPricing = new[] { "Free", "Paid", "Freemium", "Free Audit", "Subscription Required", "Price Not Verified" };
            if (!string.IsNullOrWhiteSpace(dto.PricingType) && validPricing.Contains(dto.PricingType))
            {
                item.PricingType = dto.PricingType;
                item.IsFree = dto.PricingType == "Free";
                item.PriceAmount = dto.PricingType == "Free" ? null : dto.PriceAmount;
                item.PriceCurrency = dto.PriceCurrency?.Trim().ToUpperInvariant() ?? item.PriceCurrency;
                item.LastVerifiedAt = dto.PricingType == "Price Not Verified" ? null : DateTime.UtcNow;
            }
            await _db.SaveChangesAsync();
            await _notifications.BroadcastCatalogUpdateAsync("resources");
            return Ok(new { success = true, resource = new { item.Id, item.Title, item.PricingType, item.IsFree, item.PriceAmount, item.PriceCurrency } });
        }

        [HttpPost("work-plan-templates")]
        public async Task<IActionResult> CreateWorkPlanTemplate([FromBody] CreateTemplateDto dto)
        {
            var admin = await AuthorizeAdminAsync();
            if (admin == null) return Unauthorized(new { success = false, message = "Admin authorization required." });

            if (string.IsNullOrWhiteSpace(dto?.Title))
                return BadRequest(new { success = false, message = "Template title is required." });

            var tpl = new WorkPlanTemplate
            {
                Title = dto.Title.Trim(),
                CareerName = string.IsNullOrWhiteSpace(dto.CareerName) ? "Full Stack Developer" : dto.CareerName.Trim(),
                DurationDays = dto.DurationDays > 0 ? dto.DurationDays : 30,
                DailyMinutes = dto.DailyMinutes > 0 ? dto.DailyMinutes : 120,
                Summary = dto.Summary?.Trim(),
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
            _db.WorkPlanTemplates.Add(tpl);
            await _db.SaveChangesAsync();
            await _auditService.LogAsync(admin.Id, admin.Email, "CreateWorkPlanTemplate", "Admin",
                HttpContext.Connection.RemoteIpAddress?.ToString(), $"Added work plan template '{tpl.Title}'");

            return Ok(new { success = true, template = tpl });
        }

        [HttpPost("mentors/{id}/approve")]
        public async Task<IActionResult> ApproveMentor(int id)
        {
            var admin = await AuthorizeAdminAsync();
            if (admin == null) return Unauthorized(new { success = false, message = "Admin authorization required." });

            var mentor = await _db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.Id == id);
            if (mentor == null) return NotFound(new { success = false, message = "Mentor not found." });

            mentor.IsApproved = true;
            mentor.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            await _auditService.LogAsync(admin.Id, admin.Email, "ApproveMentor", "Admin",
                HttpContext.Connection.RemoteIpAddress?.ToString(), $"Approved mentor {mentor.User.Email}");
            await _notifications.CreateAsync(
                mentor.UserId,
                "Mentor Application Approved!",
                "Your CareerPath mentor profile has been approved by Admin. Students can now book paid sessions with you.",
                "Success",
                "mentor-dashboard.html");
            await _notifications.BroadcastCatalogUpdateAsync("mentors");

            return Ok(new { success = true, message = $"{mentor.User.FullName} approved as mentor." });
        }

        [HttpPost("mentors/{id}/reject")]
        public async Task<IActionResult> RejectMentor(int id)
        {
            var admin = await AuthorizeAdminAsync();
            if (admin == null) return Unauthorized(new { success = false, message = "Admin authorization required." });

            var mentor = await _db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.Id == id);
            if (mentor == null) return NotFound(new { success = false, message = "Mentor not found." });

            var email = mentor.User.Email;
            var userId = mentor.UserId;
            _db.MentorProfiles.Remove(mentor);
            await _db.SaveChangesAsync();
            await _auditService.LogAsync(admin.Id, admin.Email, "RejectMentor", "Admin",
                HttpContext.Connection.RemoteIpAddress?.ToString(), $"Rejected mentor {email}");
            await _notifications.CreateAsync(
                userId,
                "Mentor Application Update",
                "Your mentor application was not approved at this time.",
                "Warning",
                "mentor-dashboard.html");
            await _notifications.BroadcastCatalogUpdateAsync("mentors");

            return Ok(new { success = true, message = "Mentor request rejected." });
        }

        [HttpPost("users/{id}/toggle")]
        public async Task<IActionResult> ToggleUser(string id)
        {
            var admin = await AuthorizeAdminAsync();
            if (admin == null) return Unauthorized(new { success = false, message = "Admin authorization required." });

            var target = await _userManager.FindByIdAsync(id);
            if (target == null) return NotFound(new { success = false, message = "User not found." });
            if (target.Id == admin.Id) return BadRequest(new { success = false, message = "Cannot suspend your own admin account." });

            target.IsActive = !target.IsActive;
            await _userManager.UpdateAsync(target);
            await _auditService.LogAsync(admin.Id, admin.Email, target.IsActive ? "ActivateUser" : "SuspendUser", "Admin",
                HttpContext.Connection.RemoteIpAddress?.ToString(), $"Toggled status for {target.Email} to {(target.IsActive ? "Active" : "Suspended")}");

            return Ok(new { success = true, isActive = target.IsActive, status = target.IsActive ? "Active" : "Suspended" });
        }

        [HttpPost("users")]
        public async Task<IActionResult> CreateUser([FromBody] AdminCreateUserDto dto)
        {
            var admin = await AuthorizeAdminAsync();
            if (admin == null) return Unauthorized(new { success = false, message = "Admin authorization required." });

            if (string.IsNullOrWhiteSpace(dto?.Email) || string.IsNullOrWhiteSpace(dto?.FullName) || string.IsNullOrWhiteSpace(dto?.Password))
                return BadRequest(new { success = false, message = "Full name, email, and password are required." });

            var email = dto.Email.Trim();
            if (await _userManager.FindByEmailAsync(email) != null)
                return BadRequest(new { success = false, message = "An account with this email already exists." });

            var role = string.Equals(dto.Role, "Mentor", StringComparison.OrdinalIgnoreCase) ? "Mentor" : "Student";
            var user = new ApplicationUser
            {
                FullName = dto.FullName.Trim(),
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            var createRes = await _userManager.CreateAsync(user, dto.Password);
            if (!createRes.Succeeded)
                return BadRequest(new { success = false, message = string.Join(" ", createRes.Errors.Select(e => e.Description)) });

            await _userManager.AddToRoleAsync(user, role);

            if (role == "Student")
            {
                _db.StudentProfiles.Add(new StudentProfile
                {
                    UserId = user.Id,
                    University = string.IsNullOrWhiteSpace(dto.University) ? "Partner University" : dto.University.Trim(),
                    Degree = "B.Tech",
                    Branch = string.IsNullOrWhiteSpace(dto.Branch) ? "Computer Science" : dto.Branch.Trim(),
                    GraduationYear = 2026,
                    TargetCareerRoleId = 1,
                    LastActiveAt = DateTime.UtcNow
                });
            }
            else
            {
                _db.MentorProfiles.Add(new MentorProfile
                {
                    UserId = user.Id,
                    Company = string.IsNullOrWhiteSpace(dto.Company) ? "Industry Partner" : dto.Company.Trim(),
                    JobTitle = string.IsNullOrWhiteSpace(dto.JobTitle) ? "Career Mentor" : dto.JobTitle.Trim(),
                    YearsOfExperience = dto.YearsOfExperience > 0 ? dto.YearsOfExperience : 5,
                    Expertise = string.IsNullOrWhiteSpace(dto.Expertise) ? "Career Guidance, Mentoring" : dto.Expertise.Trim(),
                    Bio = $"{dto.JobTitle ?? "Mentor"} at {dto.Company ?? "Industry Partner"} mentoring students.",
                    Rating = 4.8,
                    IsApproved = dto.AutoApprove,
                    IsAvailable = true,
                    UpdatedAt = DateTime.UtcNow
                });
            }

            await _db.SaveChangesAsync();
            await _notifications.CreateAsync(
                user.Id,
                $"Welcome to CareerPath ({role})",
                $"Your {role} account was added by Admin ({admin.Email}).",
                "Info",
                role == "Mentor" ? "mentor-dashboard.html" : "dashboard.html",
                category: "System",
                senderUserId: admin.Id);

            var allAdminIds = (await _userManager.GetUsersInRoleAsync("Admin")).Select(u => u.Id);
            await _notifications.CreateForUsersAsync(
                allAdminIds,
                $"New {role} Added: {user.FullName}",
                $"{user.FullName} ({email}) was added to the {role} directory.",
                "Success",
                "admin.html",
                category: "System",
                senderUserId: admin.Id);

            await _auditService.LogAsync(admin.Id, admin.Email, "AdminCreatedUser", "Admin",
                HttpContext.Connection.RemoteIpAddress?.ToString(), $"Admin added {role}: {email}");
            if (role == "Mentor")
                await _notifications.BroadcastCatalogUpdateAsync("mentors");

            return Ok(new
            {
                success = true,
                message = $"{role} '{user.FullName}' added to portal.",
                user = new
                {
                    id = user.Id,
                    name = user.FullName,
                    email = user.Email,
                    role,
                    status = "Active",
                    isActive = true,
                    joined = user.CreatedAt.ToString("MMM dd, yyyy")
                }
            });
        }
    }

    public class AdminCreateUserDto
    {
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string Role { get; set; } = "Student";
        public string? University { get; set; }
        public string? Branch { get; set; }
        public string? Company { get; set; }
        public string? JobTitle { get; set; }
        public int YearsOfExperience { get; set; } = 5;
        public string? Expertise { get; set; }
        public bool AutoApprove { get; set; } = true;
    }

    public class CreateAnnouncementDto
    {
        public string Title { get; set; } = string.Empty;
        public string Audience { get; set; } = "All Users";
        public string Body { get; set; } = string.Empty;
    }

    public class AdminCreateSkillDto
    {
        public string Name { get; set; } = string.Empty;
        public string? Category { get; set; }
        public string? Description { get; set; }
    }

    public class AdminCareerSkillReqDto
    {
        public int SkillId { get; set; }
        public int RequiredLevel { get; set; } = 75;
        public string Priority { get; set; } = "High";
    }

    public class AdminCreateCareerDto
    {
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? DemandLevel { get; set; }
        public string? AverageSalary { get; set; }
        public List<AdminCareerSkillReqDto>? RequiredSkills { get; set; }
    }

    public class AdminCreateAssessmentDto
    {
        public string Title { get; set; } = string.Empty;
        public string? Category { get; set; }
        public string? Difficulty { get; set; }
        public int DurationMinutes { get; set; } = 25;
        public string? Description { get; set; }
    }

    public class AdminCreateResourceDto
    {
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? Provider { get; set; }
        public string? ResourceType { get; set; }
        public string? Difficulty { get; set; }
        public int EstimatedHours { get; set; } = 15;
        public string? Url { get; set; }
        public bool IsFree { get; set; } = false;
        public string? PricingType { get; set; }
        public decimal? PriceAmount { get; set; }
        public string? PriceCurrency { get; set; }
        public string? Category { get; set; }
        public bool? HasCertificate { get; set; }
        public string? Language { get; set; }
        public int? SkillId { get; set; }
        public int? TargetCareerRoleId { get; set; }
    }

    [ApiController]
    [Route("api/notifications")]
    public class NotificationsApiController : ControllerBase
    {
        private readonly ApplicationDbContext _db;
        private readonly NotificationService _notifications;
        private readonly IDataProtectionProvider _dataProtection;

        public NotificationsApiController(ApplicationDbContext db, NotificationService notifications, IDataProtectionProvider dataProtection)
        {
            _db = db;
            _notifications = notifications;
            _dataProtection = dataProtection;
        }

        [HttpGet]
        public async Task<IActionResult> GetMyNotifications([FromQuery] string? category = null, [FromQuery] string? search = null, [FromQuery] bool unreadOnly = false)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized(new { success = false, message = "Authentication required." });

            var query = _db.Notifications.Where(n => n.UserId == payload.UserId && !n.IsArchived);
            if (!string.IsNullOrWhiteSpace(category) && !string.Equals(category, "All", StringComparison.OrdinalIgnoreCase))
                query = query.Where(n => n.Category == category);
            if (unreadOnly)
                query = query.Where(n => !n.IsRead);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim().ToLower();
                query = query.Where(n => n.Title.ToLower().Contains(q) || (n.Message != null && n.Message.ToLower().Contains(q)));
            }

            var items = await query
                .OrderByDescending(n => n.CreatedAt)
                .Take(50)
                .Select(n => new
                {
                    n.Id,
                    n.Title,
                    n.Message,
                    n.Type,
                    n.Category,
                    n.Priority,
                    n.RelatedEntityType,
                    n.RelatedEntityId,
                    n.IsRead,
                    n.ActionUrl,
                    createdAt = n.CreatedAt.ToString("MMM dd, HH:mm")
                })
                .ToListAsync();

            var unreadCount = await _db.Notifications.CountAsync(n => n.UserId == payload.UserId && !n.IsRead && !n.IsArchived);

            return Ok(new { success = true, unreadCount, notifications = items });
        }

        [HttpPost("{id}/read")]
        public async Task<IActionResult> MarkRead(int id)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized();

            var item = await _db.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.UserId == payload.UserId);
            if (item != null)
            {
                item.IsRead = true;
                item.ReadAt = DateTime.UtcNow;
                await _db.SaveChangesAsync();
            }
            var unreadCount = await _db.Notifications.CountAsync(n => n.UserId == payload.UserId && !n.IsRead && !n.IsArchived);
            return Ok(new { success = true, unreadCount });
        }

        [HttpPost("read-all")]
        public async Task<IActionResult> MarkAllRead()
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized();

            await _notifications.MarkAllReadAsync(payload.UserId);
            return Ok(new { success = true, unreadCount = 0 });
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> ArchiveNotification(int id)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized();

            var item = await _db.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.UserId == payload.UserId);
            if (item == null) return NotFound();

            item.IsArchived = true;
            item.IsRead = true;
            await _db.SaveChangesAsync();

            var unreadCount = await _db.Notifications.CountAsync(n => n.UserId == payload.UserId && !n.IsRead && !n.IsArchived);
            return Ok(new { success = true, unreadCount });
        }
    }

    [ApiController]
    [Route("api/payments")]
    public class PaymentsApiController : ControllerBase
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly NotificationService _notifications;
        private readonly AuditService _auditService;
        private readonly IDataProtectionProvider _dataProtection;
        private readonly IConfiguration _config;

        public PaymentsApiController(
            ApplicationDbContext db,
            UserManager<ApplicationUser> userManager,
            NotificationService notifications,
            AuditService auditService,
            IDataProtectionProvider dataProtection,
            IConfiguration config)
        {
            _db = db;
            _userManager = userManager;
            _notifications = notifications;
            _auditService = auditService;
            _dataProtection = dataProtection;
            _config = config;
        }

        private static int ResolveSessionFee(string? sessionType, int yearsExp)
        {
            if (!string.IsNullOrWhiteSpace(sessionType))
            {
                if (sessionType.Contains("Mock", StringComparison.OrdinalIgnoreCase)) return 999;
                if (sessionType.Contains("Resume", StringComparison.OrdinalIgnoreCase)) return 299;
                if (sessionType.Contains("Skill", StringComparison.OrdinalIgnoreCase)) return 699;
            }
            return yearsExp >= 10 ? 799 : yearsExp >= 8 ? 699 : 499;
        }

        [HttpGet("config")]
        public IActionResult GetRazorpayConfig()
        {
            var keyId = _config["Razorpay:KeyId"];
            var keySecret = _config["Razorpay:KeySecret"];
            bool hasLiveKey = !string.IsNullOrWhiteSpace(keyId) && !string.IsNullOrWhiteSpace(keySecret) && keyId.StartsWith("rzp_test_");
            return Ok(new
            {
                gateway = "Razorpay Test Mode",
                mode = _config["Razorpay:Mode"] ?? "Test",
                keyId = hasLiveKey ? keyId : "rzp_test_CareerPathSandbox",
                hasLiveSandboxKey = hasLiveKey,
                currency = "INR"
            });
        }

        [HttpPost("create-order")]
        public async Task<IActionResult> CreateOrder([FromBody] CreateOrderDto dto)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized(new { success = false, message = "Please sign in as Student to pay and book." });

            var user = await _userManager.FindByIdAsync(payload.UserId);
            if (user == null) return Unauthorized();

            var mentor = await _db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.Id == dto.MentorProfileId && m.IsApproved);
            if (mentor == null) return NotFound(new { success = false, message = "Selected mentor not found." });

            int amountInr = ResolveSessionFee(dto.SessionType, mentor.YearsOfExperience);
            int amountPaise = amountInr * 100;

            string orderId = $"order_test_{Guid.NewGuid().ToString("N")[..10]}";
            var keyId = _config["Razorpay:KeyId"];
            var keySecret = _config["Razorpay:KeySecret"];
            bool hasLiveKey = !string.IsNullOrWhiteSpace(keyId) && !string.IsNullOrWhiteSpace(keySecret) && keyId.StartsWith("rzp_test_");

            // If user configured a real Razorpay Test Key & Secret in appsettings.json, create real order via Razorpay API
            if (hasLiveKey)
            {
                try
                {
                    using var http = new HttpClient();
                    var authBytes = Encoding.ASCII.GetBytes($"{keyId}:{keySecret}");
                    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(authBytes));
                    var body = JsonSerializer.Serialize(new
                    {
                        amount = amountPaise,
                        currency = "INR",
                        receipt = $"rcpt_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}"
                    });
                    var resp = await http.PostAsync("https://api.razorpay.com/v1/orders", new StringContent(body, Encoding.UTF8, "application/json"));
                    if (resp.IsSuccessStatusCode)
                    {
                        var json = await resp.Content.ReadAsStringAsync();
                        using var doc = JsonDocument.Parse(json);
                        if (doc.RootElement.TryGetProperty("id", out var rzpId))
                            orderId = rzpId.GetString() ?? orderId;
                    }
                    else
                    {
                        hasLiveKey = false;
                    }
                }
                catch
                {
                    hasLiveKey = false;
                }
            }

            var tx = new PaymentTransaction
            {
                OrderId = orderId,
                StudentUserId = user.Id,
                StudentName = user.FullName,
                MentorProfileId = mentor.Id,
                MentorName = mentor.User.FullName,
                SessionType = dto.SessionType ?? "Career Guidance (45 min)",
                PreferredDate = dto.PreferredDate,
                PreferredTime = dto.PreferredTime,
                AmountInr = amountInr,
                Currency = "INR",
                Gateway = "Razorpay Test Mode",
                PaymentMethod = "Pending",
                Status = "Created",
                CreatedAt = DateTime.UtcNow
            };
            _db.PaymentTransactions.Add(tx);
            await _db.SaveChangesAsync();

            return Ok(new
            {
                success = true,
                orderId,
                amountInr,
                amountPaise,
                currency = "INR",
                keyId = hasLiveKey ? keyId : "rzp_test_CareerPathSandbox",
                liveRazorpayModal = hasLiveKey,
                studentName = user.FullName,
                studentEmail = user.Email,
                mentorName = mentor.User.FullName
            });
        }

        [HttpPost("verify-and-book")]
        public async Task<IActionResult> VerifyAndBook([FromBody] VerifyPaymentDto dto)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized(new { success = false, message = "Authentication required." });

            var tx = await _db.PaymentTransactions.FirstOrDefaultAsync(p => p.OrderId == dto.OrderId && p.StudentUserId == payload.UserId);
            if (tx == null) return NotFound(new { success = false, message = "Payment order not found." });

            var keySecret = _config["Razorpay:KeySecret"];
            if (!string.IsNullOrWhiteSpace(keySecret) && !string.IsNullOrWhiteSpace(dto.RazorpaySignature) && !dto.RazorpaySignature.StartsWith("sig_test_"))
            {
                using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(keySecret));
                var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes($"{dto.OrderId}|{dto.RazorpayPaymentId}"));
                var expectedSig = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
                if (expectedSig != dto.RazorpaySignature)
                    return BadRequest(new { success = false, message = "Invalid Razorpay payment signature." });
            }

            var studentProfile = await _db.StudentProfiles.Include(s => s.User).FirstOrDefaultAsync(s => s.UserId == payload.UserId);
            if (studentProfile == null)
            {
                studentProfile = new StudentProfile { UserId = payload.UserId, TargetCareerRoleId = 1 };
                _db.StudentProfiles.Add(studentProfile);
                await _db.SaveChangesAsync();
                studentProfile = await _db.StudentProfiles.Include(s => s.User).FirstAsync(s => s.Id == studentProfile.Id);
            }

            var mentor = await _db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.Id == tx.MentorProfileId);
            if (mentor == null) return NotFound(new { success = false, message = "Mentor not found." });

            string payId = !string.IsNullOrWhiteSpace(dto.RazorpayPaymentId)
                ? dto.RazorpayPaymentId
                : $"pay_test_{Guid.NewGuid().ToString("N")[..10]}";

            var req = new MentorshipRequest
            {
                StudentProfileId = studentProfile.Id,
                MentorProfileId = mentor.Id,
                TargetCareerTitle = studentProfile.TargetCareerRole?.Title ?? "Full Stack Developer",
                AreasOfHelp = tx.SessionType,
                PreferredDate = tx.PreferredDate,
                PreferredTime = tx.PreferredTime,
                Message = $"{dto.Message ?? "Requesting mentorship guidance."} [Slot: {tx.PreferredDate} {tx.PreferredTime} | Paid ₹{tx.AmountInr} via Razorpay ({payId})]",
                Status = "Pending",
                RequestedAt = DateTime.UtcNow
            };
            _db.MentorshipRequests.Add(req);
            await _db.SaveChangesAsync();

            tx.PaymentId = payId;
            tx.Signature = dto.RazorpaySignature ?? "sig_test_verified";
            tx.PaymentMethod = dto.PaymentMethod ?? "UPI (success@razorpay)";
            tx.Status = "Paid";
            tx.MentorshipRequestId = req.Id;
            await _db.SaveChangesAsync();

            // Notify Mentor
            await _notifications.CreateAsync(
                mentor.UserId,
                $"New Paid Meeting Request (₹{tx.AmountInr})",
                $"{studentProfile.User.FullName} booked {tx.SessionType} on {tx.PreferredDate} ({tx.PreferredTime}). Payment ID: {payId}.",
                "Success",
                "mentor-dashboard.html#requests",
                category: "Mentorship",
                priority: "High",
                senderUserId: studentProfile.UserId,
                relatedEntityType: "MentorshipRequest",
                relatedEntityId: req.Id);

            // Notify All Admins
            var admins = await _userManager.GetUsersInRoleAsync("Admin");
            foreach (var adm in admins)
            {
                await _notifications.CreateAsync(
                    adm.Id,
                    $"Razorpay Booking ₹{tx.AmountInr}: {studentProfile.User.FullName}",
                    $"{studentProfile.User.FullName} paid ₹{tx.AmountInr} ({payId}) for a meeting with {mentor.User.FullName}.",
                    "Success",
                    "admin.html",
                    category: "Mentorship",
                    senderUserId: studentProfile.UserId);
            }

            // Notify Student
            await _notifications.CreateAsync(
                studentProfile.UserId,
                $"Payment Confirmed (₹{tx.AmountInr})",
                $"Your booking with {mentor.User.FullName} is sent! Payment ID: {payId}.",
                "Success",
                "mentors.html",
                category: "Mentorship",
                senderUserId: studentProfile.UserId);

            await _auditService.LogAsync(studentProfile.UserId, studentProfile.User.Email, "RazorpayMentorshipBooked", "Payments",
                HttpContext.Connection.RemoteIpAddress?.ToString(), $"Paid ₹{tx.AmountInr} (Order {tx.OrderId}, Payment {payId}) for {mentor.User.FullName}");

            return Ok(new
            {
                success = true,
                message = $"Payment ₹{tx.AmountInr} confirmed! {mentor.User.FullName} and Admin have been notified.",
                paymentId = payId,
                orderId = tx.OrderId,
                amountInr = tx.AmountInr,
                requestId = req.Id
            });
        }
    }

    public class CreateOrderDto
    {
        public int MentorProfileId { get; set; }
        public string? SessionType { get; set; }
        public string? PreferredDate { get; set; }
        public string? PreferredTime { get; set; }
    }

    public class VerifyPaymentDto
    {
        public string OrderId { get; set; } = string.Empty;
        public string? RazorpayPaymentId { get; set; }
        public string? RazorpaySignature { get; set; }
        public string? PaymentMethod { get; set; }
        public string? Message { get; set; }
    }

    public class CreateTemplateDto
    {
        public string Title { get; set; } = string.Empty;
        public string? CareerName { get; set; }
        public int DurationDays { get; set; } = 30;
        public int DailyMinutes { get; set; } = 120;
        public string? Summary { get; set; }
    }

    // ═══════════════════════════════════════════════════════════════════════
    // PERSONALIZED DAILY WORK PLAN API (STUDENT + MENTOR WORK PLAN MANAGER)
    // ═══════════════════════════════════════════════════════════════════════
    [ApiController]
    public class WorkPlanApiController : ControllerBase
    {
        private readonly ApplicationDbContext _db;
        private readonly WorkPlanService _workPlanService;
        private readonly SkillGapService _skillGapService;
        private readonly NotificationService _notifications;
        private readonly IDataProtectionProvider _dataProtection;

        public WorkPlanApiController(
            ApplicationDbContext db,
            WorkPlanService workPlanService,
            SkillGapService skillGapService,
            NotificationService notifications,
            IDataProtectionProvider dataProtection)
        {
            _db = db;
            _workPlanService = workPlanService;
            _skillGapService = skillGapService;
            _notifications = notifications;
            _dataProtection = dataProtection;
        }

        private static object SerializePlan(WorkPlan plan) => new
        {
            plan.Id,
            plan.Title,
            careerTitle = plan.CareerRole?.Title ?? "Full Stack Developer",
            plan.TotalDays,
            plan.CurrentDay,
            plan.DailyHours,
            plan.OverallProgress,
            plan.Status,
            plan.CreatedByRole,
            days = plan.Days.OrderBy(d => d.DayNumber).Select(d => new
            {
                d.Id,
                d.DayNumber,
                d.Title,
                d.Objective,
                d.EstimatedMinutes,
                d.Status,
                tasksCompleted = d.Tasks.Count(t => t.Status == "Approved" || t.Status == "Submitted" || t.Status == "Skipped" || t.Status == "Rescheduled"),
                tasksTotal = d.Tasks.Count,
                tasks = d.Tasks.OrderBy(t => t.OrderIndex).Select(t => new
                {
                    t.Id,
                    t.OrderIndex,
                    t.Title,
                    t.Description,
                    t.EstimatedMinutes,
                    t.Priority,
                    t.TaskType,
                    t.ResourceTitle,
                    t.ResourceUrl,
                    t.RequiresSubmission,
                    t.SubmissionUrl,
                    t.SubmissionNotes,
                    t.MentorFeedback,
                    t.Status,
                    t.DueDate
                })
            })
        };

        [HttpGet("api/work-plans/current")]
        public async Task<IActionResult> GetCurrentPlan()
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized(new { success = false, message = "Authentication required." });

            var sp = await _db.StudentProfiles.FirstOrDefaultAsync(s => s.UserId == payload.UserId);
            if (sp == null)
            {
                sp = new StudentProfile { UserId = payload.UserId, TargetCareerRoleId = 1 };
                _db.StudentProfiles.Add(sp);
                await _db.SaveChangesAsync();
            }

            var plan = await _workPlanService.GetOrCreatePlanForStudentAsync(sp.Id, sp.TargetCareerRoleId ?? 1, 2);
            return Ok(new { success = true, plan = SerializePlan(plan) });
        }

        [HttpPost("api/work-plans/generate")]
        public async Task<IActionResult> GeneratePlan([FromBody] GeneratePlanDto dto)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized(new { success = false, message = "Authentication required." });

            var sp = await _db.StudentProfiles.FirstOrDefaultAsync(s => s.UserId == payload.UserId);
            if (sp == null) return NotFound();

            if (dto.CareerRoleId.HasValue)
            {
                sp.TargetCareerRoleId = dto.CareerRoleId.Value;
                await _db.SaveChangesAsync();
            }

            var plan = await _workPlanService.GetOrCreatePlanForStudentAsync(sp.Id, sp.TargetCareerRoleId, dto.DailyHours ?? 2, forceRegenerate: true);
            await _notifications.CreateAsync(payload.UserId, "New 30-Day Work Plan Generated", $"{plan.Title} is ready. Day 1 is unlocked!", "Success", "work-plan.html");
            return Ok(new { success = true, message = $"{plan.Title} generated!", plan = SerializePlan(plan) });
        }

        [HttpPost("api/work-plan-tasks/{id}/status")]
        public async Task<IActionResult> UpdateTaskStatus(int id, [FromBody] UpdateTaskStatusDto dto)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized(new { success = false, message = "Authentication required." });

            var task = await _db.WorkPlanTasks
                .Include(t => t.WorkPlanDay).ThenInclude(d => d.WorkPlan).ThenInclude(w => w.StudentProfile)
                .FirstOrDefaultAsync(t => t.Id == id);
            if (task == null) return NotFound(new { success = false, message = "Task not found." });
            if (task.WorkPlanDay.WorkPlan.StudentProfile.UserId != payload.UserId)
                return StatusCode(403, new { success = false, message = "Not authorized for another student's work plan." });

            var allowed = new[] { "Available", "In Progress", "Submitted", "Approved", "Skipped", "Rescheduled" };
            string targetStatus = allowed.Contains(dto.Status) ? dto.Status : "Approved";

            // Students cannot self-approve mentor-assigned or mandatory submission tasks
            if (targetStatus == "Approved" && (task.RequiresSubmission || string.Equals(task.ResourceTitle, "Mentor Assigned", StringComparison.OrdinalIgnoreCase)))
                return StatusCode(403, new { success = false, message = "Submission/Mentor-assigned tasks must be Submitted for Mentor review." });

            if (targetStatus == "Rescheduled")
            {
                var nextDay = await _db.WorkPlanDays
                    .Include(d => d.Tasks)
                    .FirstOrDefaultAsync(d => d.WorkPlanId == task.WorkPlanDay.WorkPlanId && d.DayNumber == task.WorkPlanDay.DayNumber + 1);
                if (nextDay != null)
                {
                    var cleanTitle = task.Title.EndsWith(" (Carried Forward)", StringComparison.OrdinalIgnoreCase)
                        ? task.Title : $"{task.Title} (Carried Forward)";
                    nextDay.Tasks.Add(new WorkPlanTask
                    {
                        OrderIndex = nextDay.Tasks.Count + 1,
                        Title = cleanTitle,
                        Description = task.Description,
                        EstimatedMinutes = task.EstimatedMinutes,
                        Priority = task.Priority,
                        TaskType = task.TaskType,
                        ResourceTitle = task.ResourceTitle,
                        ResourceUrl = task.ResourceUrl,
                        RequiresSubmission = task.RequiresSubmission,
                        Status = nextDay.Status == "Locked" ? "Locked" : "Available",
                        DueDate = DateTime.UtcNow.AddDays(nextDay.DayNumber - 1).ToString("MMM dd, yyyy")
                    });
                }
            }

            task.Status = targetStatus;
            if (!string.IsNullOrWhiteSpace(dto.SubmissionUrl)) task.SubmissionUrl = dto.SubmissionUrl.Trim();
            if (!string.IsNullOrWhiteSpace(dto.SubmissionNotes)) task.SubmissionNotes = dto.SubmissionNotes.Trim();
            if (targetStatus == "Approved" || targetStatus == "Submitted")
                task.CompletedAt = DateTime.UtcNow;

            if (task.WorkPlanDay.Status == "Available")
                task.WorkPlanDay.Status = "In Progress";

            await _db.SaveChangesAsync();

            await _workPlanService.RecalculateProgressAsync(task.WorkPlanDay.WorkPlanId);

            // If student submitted evidence/work, notify connected Mentor(s) in real time
            if (targetStatus == "Submitted")
            {
                var studentName = (await _db.Users.FindAsync(payload.UserId))?.FullName ?? "Student";
                var mentorIds = await _db.MentorshipRequests
                    .Include(r => r.MentorProfile)
                    .Where(r => r.StudentProfileId == task.WorkPlanDay.WorkPlan.StudentProfileId && r.Status == "Accepted")
                    .Select(r => r.MentorProfile.UserId)
                    .Distinct()
                    .ToListAsync();
                foreach (var mUid in mentorIds)
                {
                    await _notifications.CreateAsync(
                        mUid,
                        $"Task Submitted for Review: {task.Title}",
                        $"{studentName} submitted Day {task.WorkPlanDay.DayNumber} work.",
                        "Info",
                        "mentor-dashboard.html#workplans",
                        category: task.TaskType == "Project" ? "Projects" : "WorkPlan",
                        priority: "High",
                        senderUserId: payload.UserId,
                        relatedEntityType: "WorkPlanTask",
                        relatedEntityId: task.Id);
                }
            }

            var updated = await _workPlanService.GetOrCreatePlanForStudentAsync(task.WorkPlanDay.WorkPlan.StudentProfileId);
            return Ok(new { success = true, message = $"Task marked as {targetStatus}.", plan = SerializePlan(updated) });
        }

        [HttpPost("api/work-plans/next-day")]
        public async Task<IActionResult> MoveToNextDay()
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null) return Unauthorized(new { success = false, message = "Authentication required." });

            var sp = await _db.StudentProfiles.FirstOrDefaultAsync(s => s.UserId == payload.UserId);
            if (sp == null) return NotFound();

            var plan = await _workPlanService.GetOrCreatePlanForStudentAsync(sp.Id, sp.TargetCareerRoleId ?? 1, 2);
            var currentDay = plan.Days.FirstOrDefault(d => d.DayNumber == plan.CurrentDay);
            if (currentDay == null) return BadRequest(new { success = false, message = "Current day not found." });

            // Carry forward any remaining Available / In Progress tasks automatically so student is never stuck
            var nextDay = plan.Days.FirstOrDefault(d => d.DayNumber == plan.CurrentDay + 1);
            foreach (var t in currentDay.Tasks.Where(t => t.Status == "Available" || t.Status == "In Progress" || t.Status == "Locked").ToList())
            {
                t.Status = "Rescheduled";
                if (nextDay != null)
                {
                    var cleanTitle = t.Title.EndsWith(" (Carried Forward)", StringComparison.OrdinalIgnoreCase)
                        ? t.Title : $"{t.Title} (Carried Forward)";
                    nextDay.Tasks.Add(new WorkPlanTask
                    {
                        OrderIndex = nextDay.Tasks.Count + 1,
                        Title = cleanTitle,
                        Description = t.Description,
                        EstimatedMinutes = t.EstimatedMinutes,
                        Priority = t.Priority,
                        TaskType = t.TaskType,
                        ResourceTitle = t.ResourceTitle,
                        ResourceUrl = t.ResourceUrl,
                        RequiresSubmission = t.RequiresSubmission,
                        Status = "Available",
                        DueDate = DateTime.UtcNow.AddDays(nextDay.DayNumber - 1).ToString("MMM dd, yyyy")
                    });
                }
            }

            currentDay.Status = "Completed";
            currentDay.CompletedAt = DateTime.UtcNow;

            if (nextDay != null)
            {
                nextDay.Status = "Available";
                nextDay.UnlockedAt = DateTime.UtcNow;
                foreach (var nt in nextDay.Tasks.Where(x => x.Status == "Locked"))
                    nt.Status = "Available";
                plan.CurrentDay = nextDay.DayNumber;
                await _notifications.CreateAsync(payload.UserId, $"Day {nextDay.DayNumber} Unlocked!", $"Great progress! {nextDay.Title} is now available in your work plan.", "Success", "work-plan.html");
            }
            else
            {
                plan.Status = "Completed";
                await _notifications.CreateAsync(payload.UserId, "30-Day Work Plan Completed!", "Congratulations on completing all 30 days of your career work plan!", "Success", "work-plan.html");
            }

            await _db.SaveChangesAsync();
            await _workPlanService.RecalculateProgressAsync(plan.Id);

            var refreshed = await _workPlanService.GetOrCreatePlanForStudentAsync(sp.Id);
            return Ok(new
            {
                success = true,
                message = nextDay != null ? $"Day {currentDay.DayNumber} completed! Moved to Day {nextDay.DayNumber}." : "All 30 days completed!",
                plan = SerializePlan(refreshed)
            });
        }

        [HttpGet("api/mentors/work-plans")]
        public async Task<IActionResult> GetStudentWorkPlansForMentor()
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null || (payload.Role != "Mentor" && payload.Role != "Counsellor"))
                return Unauthorized(new { success = false, message = "Mentor login required." });

            var mentor = await _db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.UserId == payload.UserId);
            if (mentor == null) return NotFound(new { success = false, message = "Mentor profile not found." });

            // Enforce Mentor-Student authorization: only students with an Accepted or Pending request to THIS mentor
            var authorizedIds = await _db.MentorshipRequests
                .Where(r => r.MentorProfileId == mentor.Id && (r.Status == "Accepted" || r.Status == "Pending"))
                .Select(r => r.StudentProfileId)
                .Distinct()
                .ToListAsync();

            var students = await _db.StudentProfiles
                .Include(s => s.User)
                .Include(s => s.TargetCareerRole)
                .Include(s => s.SkillGaps).ThenInclude(g => g.Skill)
                .Where(s => authorizedIds.Contains(s.Id))
                .ToListAsync();

            var items = new List<object>();
            foreach (var s in students)
            {
                var plan = await _workPlanService.GetOrCreatePlanForStudentAsync(s.Id, s.TargetCareerRoleId ?? 1, 2);
                var topGaps = s.SkillGaps.Where(g => g.GapSize > 0).OrderByDescending(g => g.GapSize).Take(4)
                    .Select(g => new { skill = g.Skill.Name, g.CurrentLevel, g.RequiredLevel, g.GapSize, g.GapCategory }).ToList();

                items.Add(new
                {
                    studentProfileId = s.Id,
                    studentName = s.User.FullName,
                    studentEmail = s.User.Email,
                    university = s.University ?? "Partner University",
                    careerGoal = s.TargetCareerRole?.Title ?? "Full Stack Developer",
                    topGaps,
                    workPlan = SerializePlan(plan)
                });
            }

            return Ok(new { success = true, students = items });
        }

        [HttpPost("api/mentors/work-plans/add-task")]
        public async Task<IActionResult> MentorAddTask([FromBody] MentorAddTaskDto dto)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null || (payload.Role != "Mentor" && payload.Role != "Counsellor"))
                return Unauthorized(new { success = false, message = "Mentor login required." });

            var mentor = await _db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.UserId == payload.UserId);
            if (mentor == null) return NotFound(new { success = false, message = "Mentor profile not found." });

            var sp = await _db.StudentProfiles.Include(s => s.User).FirstOrDefaultAsync(s => s.Id == dto.StudentProfileId);
            if (sp == null) return NotFound(new { success = false, message = "Student not found." });

            bool isAuthorized = await _db.MentorshipRequests.AnyAsync(r =>
                r.MentorProfileId == mentor.Id && r.StudentProfileId == sp.Id && (r.Status == "Accepted" || r.Status == "Pending"));
            if (!isAuthorized)
                return StatusCode(403, new { success = false, message = "Not authorized to manage work plan for an unassigned student." });

            var plan = await _workPlanService.GetOrCreatePlanForStudentAsync(sp.Id, sp.TargetCareerRoleId ?? 1, 2);
            int targetDayNum = dto.DayNumber > 0 ? dto.DayNumber : plan.CurrentDay;
            var day = plan.Days.FirstOrDefault(d => d.DayNumber == targetDayNum) ?? plan.Days.First();

            var newTask = new WorkPlanTask
            {
                WorkPlanDayId = day.Id,
                OrderIndex = day.Tasks.Count + 1,
                Title = dto.Title.Trim(),
                Description = dto.Description?.Trim() ?? "Assigned by your Mentor / Career Counsellor.",
                EstimatedMinutes = dto.EstimatedMinutes > 0 ? dto.EstimatedMinutes : 45,
                Priority = string.IsNullOrWhiteSpace(dto.Priority) ? "High" : dto.Priority,
                TaskType = string.IsNullOrWhiteSpace(dto.TaskType) ? "Project" : dto.TaskType,
                ResourceTitle = "Mentor Assigned",
                ResourceUrl = dto.ResourceUrl,
                SkillName = dto.SkillName?.Trim(),
                AssignedBy = $"Mentor: {mentor.User?.FullName ?? "Career Mentor"}",
                RequiresSubmission = dto.RequiresSubmission,
                Status = day.Status == "Locked" ? "Locked" : "Available",
                DueDate = string.IsNullOrWhiteSpace(dto.DueDate) ? DateTime.UtcNow.AddDays(2).ToString("MMM dd, yyyy") : dto.DueDate
            };
            _db.WorkPlanTasks.Add(newTask);
            day.EstimatedMinutes += newTask.EstimatedMinutes;
            await _db.SaveChangesAsync();
            await _workPlanService.RecalculateProgressAsync(plan.Id);

            await _notifications.CreateAsync(sp.UserId, "New Task Assigned by Mentor", $"Your mentor added '{newTask.Title}' to Day {day.DayNumber} of your work plan.", "Info", "work-plan.html", category: "WorkPlan", priority: "High", senderUserId: payload.UserId, relatedEntityType: "WorkPlanTask", relatedEntityId: newTask.Id);
            return Ok(new { success = true, taskId = newTask.Id, message = $"Task added to {sp.User.FullName}'s Day {day.DayNumber}!" });
        }

        [HttpPut("api/mentors/work-plan-tasks/{id}")]
        public async Task<IActionResult> MentorUpdateTask(int id, [FromBody] MentorUpdateTaskDto dto)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null || (payload.Role != "Mentor" && payload.Role != "Counsellor"))
                return Unauthorized(new { success = false, message = "Mentor login required." });

            var mentor = await _db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.UserId == payload.UserId);
            if (mentor == null) return NotFound();

            var task = await _db.WorkPlanTasks
                .Include(t => t.WorkPlanDay).ThenInclude(d => d.WorkPlan).ThenInclude(w => w.StudentProfile)
                .FirstOrDefaultAsync(t => t.Id == id);
            if (task == null) return NotFound(new { success = false, message = "Task not found." });

            bool isAuthorized = await _db.MentorshipRequests.AnyAsync(r =>
                r.MentorProfileId == mentor.Id && r.StudentProfileId == task.WorkPlanDay.WorkPlan.StudentProfileId && (r.Status == "Accepted" || r.Status == "Pending"));
            if (!isAuthorized) return StatusCode(403, new { success = false, message = "Not authorized." });

            if (!string.IsNullOrWhiteSpace(dto.Title)) task.Title = dto.Title.Trim();
            if (dto.Description != null) task.Description = dto.Description.Trim();
            if (!string.IsNullOrWhiteSpace(dto.Priority)) task.Priority = dto.Priority.Trim();
            if (!string.IsNullOrWhiteSpace(dto.DueDate)) task.DueDate = dto.DueDate.Trim();
            if (!string.IsNullOrWhiteSpace(dto.ResourceUrl)) task.ResourceUrl = dto.ResourceUrl.Trim();
            if (!string.IsNullOrWhiteSpace(dto.SkillName)) task.SkillName = dto.SkillName.Trim();
            await _db.SaveChangesAsync();

            await _notifications.CreateAsync(task.WorkPlanDay.WorkPlan.StudentProfile.UserId, $"Work Plan Updated: {task.Title}", $"{mentor.User.FullName} updated task details (Priority: {task.Priority}, Due: {task.DueDate ?? "TBD"}).", "Info", "work-plan.html", category: "WorkPlan", senderUserId: payload.UserId);
            return Ok(new { success = true, message = "Task updated and student notified." });
        }

        [HttpDelete("api/mentors/work-plan-tasks/{id}")]
        public async Task<IActionResult> MentorDeleteTask(int id)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null || (payload.Role != "Mentor" && payload.Role != "Counsellor"))
                return Unauthorized(new { success = false, message = "Mentor login required." });

            var mentor = await _db.MentorProfiles.FirstOrDefaultAsync(m => m.UserId == payload.UserId);
            if (mentor == null) return NotFound();

            var task = await _db.WorkPlanTasks
                .Include(t => t.WorkPlanDay).ThenInclude(d => d.WorkPlan).ThenInclude(w => w.StudentProfile)
                .FirstOrDefaultAsync(t => t.Id == id);
            if (task == null) return NotFound(new { success = false, message = "Task not found." });

            bool isAuthorized = await _db.MentorshipRequests.AnyAsync(r =>
                r.MentorProfileId == mentor.Id && r.StudentProfileId == task.WorkPlanDay.WorkPlan.StudentProfileId && (r.Status == "Accepted" || r.Status == "Pending"));
            if (!isAuthorized) return StatusCode(403, new { success = false, message = "Not authorized." });

            if (task.Status == "Submitted" || task.Status == "Approved" || !string.IsNullOrWhiteSpace(task.SubmissionUrl))
                return BadRequest(new { success = false, message = "Completed or submitted task history cannot be deleted." });

            var wpId = task.WorkPlanDay.WorkPlanId;
            var studentUserId = task.WorkPlanDay.WorkPlan.StudentProfile.UserId;
            var deletedTitle = task.Title;
            _db.WorkPlanTasks.Remove(task);
            await _db.SaveChangesAsync();
            await _workPlanService.RecalculateProgressAsync(wpId);

            await _notifications.CreateAsync(studentUserId, $"Task Removed from Work Plan", $"Your mentor removed unstarted task '{deletedTitle}'.", "Info", "work-plan.html", category: "WorkPlan", senderUserId: payload.UserId);
            return Ok(new { success = true, message = "Unstarted task removed while preserving completed history." });
        }

        [HttpPost("api/mentors/work-plan-tasks/{id}/review")]
        public async Task<IActionResult> MentorReviewTask(int id, [FromBody] MentorReviewTaskDto dto)
        {
            var payload = ApiTokenHelper.ValidateToken(_dataProtection, Request.Headers.Authorization.FirstOrDefault());
            if (payload == null || (payload.Role != "Mentor" && payload.Role != "Counsellor"))
                return Unauthorized(new { success = false, message = "Mentor login required." });

            var mentor = await _db.MentorProfiles.FirstOrDefaultAsync(m => m.UserId == payload.UserId);
            if (mentor == null) return NotFound();

            var task = await _db.WorkPlanTasks
                .Include(t => t.WorkPlanDay).ThenInclude(d => d.WorkPlan).ThenInclude(w => w.StudentProfile).ThenInclude(s => s.User)
                .FirstOrDefaultAsync(t => t.Id == id);
            if (task == null) return NotFound(new { success = false, message = "Task not found." });

            bool isAuthorized = await _db.MentorshipRequests.AnyAsync(r =>
                r.MentorProfileId == mentor.Id && r.StudentProfileId == task.WorkPlanDay.WorkPlan.StudentProfileId && (r.Status == "Accepted" || r.Status == "Pending"));
            if (!isAuthorized)
                return StatusCode(403, new { success = false, message = "Not authorized to review tasks for an unassigned student." });

            bool approve = string.Equals(dto.Decision, "Approve", StringComparison.OrdinalIgnoreCase);
            task.Status = approve ? "Approved" : "Needs Revision";
            task.MentorFeedback = dto.Feedback?.Trim();
            if (approve)
            {
                task.CompletedAt = DateTime.UtcNow;
                // When Mentor approves submitted evidence/project, verify matched skill competency cleanly
                var sp = task.WorkPlanDay.WorkPlan.StudentProfile;
                var hay = $"{task.SkillName} {task.Title} {task.Description}".ToLowerInvariant();
                var allSkills = await _db.Skills.ToListAsync();
                var matched = allSkills.Where(s => hay.Contains(s.Name.ToLowerInvariant())).ToList();
                foreach (var sk in matched)
                {
                    var ss = await _db.StudentSkillScores.FirstOrDefaultAsync(x => x.StudentProfileId == sp.Id && x.SkillId == sk.Id);
                    int verifiedScore = 80; // Level 4 Advanced on approved project evidence
                    if (ss == null)
                    {
                        _db.StudentSkillScores.Add(new StudentSkillScore
                        {
                            StudentProfileId = sp.Id,
                            SkillId = sk.Id,
                            Score = verifiedScore,
                            EvidenceSource = "MentorVerified",
                            VerificationNote = $"Approved work plan deliverable: {task.Title}",
                            LastUpdated = DateTime.UtcNow
                        });
                    }
                    else
                    {
                        ss.Score = Math.Max(ss.Score, verifiedScore);
                        ss.EvidenceSource = "MentorVerified";
                        ss.VerificationNote = $"Approved work plan deliverable: {task.Title}";
                        ss.LastUpdated = DateTime.UtcNow;
                    }
                }
            }

            await _db.SaveChangesAsync();
            if (approve && task.WorkPlanDay.WorkPlan.StudentProfile.TargetCareerRoleId.HasValue)
                await _skillGapService.CalculateAndSaveGapsAsync(task.WorkPlanDay.WorkPlan.StudentProfileId, task.WorkPlanDay.WorkPlan.StudentProfile.TargetCareerRoleId.Value);
            await _workPlanService.RecalculateProgressAsync(task.WorkPlanDay.WorkPlanId);

            await _notifications.CreateAsync(
                task.WorkPlanDay.WorkPlan.StudentProfile.UserId,
                approve ? $"Task Approved: {task.Title}" : $"Revision Requested: {task.Title}",
                string.IsNullOrWhiteSpace(dto.Feedback) ? $"Your mentor reviewed '{task.Title}'." : $"Mentor feedback: {dto.Feedback}",
                approve ? "Success" : "Warning",
                "work-plan.html",
                category: approve ? "Feedback" : "WorkPlan",
                priority: "High",
                senderUserId: payload.UserId,
                relatedEntityType: "WorkPlanTask",
                relatedEntityId: task.Id);

            return Ok(new { success = true, message = $"Task marked {task.Status} and student notified." });
        }
    }

    public class GeneratePlanDto
    {
        public int? CareerRoleId { get; set; }
        public int? DailyHours { get; set; }
    }

    public class UpdateTaskStatusDto
    {
        public string Status { get; set; } = "Approved";
        public string? SubmissionUrl { get; set; }
        public string? SubmissionNotes { get; set; }
    }

    public class MentorAddTaskDto
    {
        public int StudentProfileId { get; set; }
        public int DayNumber { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public int EstimatedMinutes { get; set; } = 45;
        public string? Priority { get; set; }
        public string? TaskType { get; set; }
        public string? ResourceUrl { get; set; }
        public string? DueDate { get; set; }
        public string? SkillName { get; set; }
        public bool RequiresSubmission { get; set; } = true;
    }

    public class MentorUpdateTaskDto
    {
        public string? Title { get; set; }
        public string? Description { get; set; }
        public string? Priority { get; set; }
        public string? DueDate { get; set; }
        public string? ResourceUrl { get; set; }
        public string? SkillName { get; set; }
    }

    public class MentorReviewTaskDto
    {
        public string Decision { get; set; } = "Approve"; // Approve | Needs Revision
        public string? Feedback { get; set; }
    }
}
