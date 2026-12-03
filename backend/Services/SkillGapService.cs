using System.Collections.Concurrent;
using CareerAI.Data;
using CareerAI.Models;
using Microsoft.EntityFrameworkCore;

namespace CareerAI.Services
{
    public class SkillGapService
    {
        private static readonly ConcurrentDictionary<int, SemaphoreSlim> _studentLocks = new();
        private readonly ApplicationDbContext _db;
        private readonly CareerAI.Backend.Engines.StudentRiskDetector _riskDetector;
        private readonly CareerAI.Backend.Engines.CompetencyScoringEngine _scoringEngine;

        public SkillGapService(
            ApplicationDbContext db,
            CareerAI.Backend.Engines.StudentRiskDetector riskDetector,
            CareerAI.Backend.Engines.CompetencyScoringEngine scoringEngine)
        {
            _db = db;
            _riskDetector = riskDetector;
            _scoringEngine = scoringEngine;
        }

        public async Task CalculateAndSaveGapsAsync(int studentProfileId, int careerRoleId)
        {
            var gate = _studentLocks.GetOrAdd(studentProfileId, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync();
            try
            {
                var student = await _db.StudentProfiles
                    .Include(s => s.SkillScores)
                    .FirstOrDefaultAsync(s => s.Id == studentProfileId);

                var careerRequirements = await _db.CareerSkillRequirements
                    .Include(r => r.Skill)
                    .Where(r => r.CareerRoleId == careerRoleId)
                    .ToListAsync();

                var oldGaps = await _db.SkillGaps
                    .Where(g => g.StudentProfileId == studentProfileId && g.CareerRoleId == careerRoleId)
                    .ToListAsync();
                if (oldGaps.Any())
                    _db.SkillGaps.RemoveRange(oldGaps);

                var newGaps = new List<SkillGap>();

                foreach (var req in careerRequirements)
                {
                    var studentScore = student?.SkillScores.FirstOrDefault(s => s.SkillId == req.SkillId);
                    int currentLevel = studentScore?.Score ?? 0;
                    int gapSize = Math.Max(0, req.RequiredLevel - currentLevel);

                    string gapCategory = gapSize switch
                    {
                        0 => "Ready",
                        <= 10 => "Ready",
                        <= 25 => "Minor",
                        <= 40 => "Moderate",
                        _ => "Critical"
                    };

                    newGaps.Add(new SkillGap
                    {
                        StudentProfileId = studentProfileId,
                        SkillId = req.SkillId,
                        CareerRoleId = careerRoleId,
                        CurrentLevel = currentLevel,
                        RequiredLevel = req.RequiredLevel,
                        GapSize = gapSize,
                        GapCategory = gapCategory,
                        Priority = req.Priority,
                        CalculatedAt = DateTime.UtcNow
                    });
                }

                await _db.SkillGaps.AddRangeAsync(newGaps);
                await _db.SaveChangesAsync();
            }
            finally
            {
                gate.Release();
            }
        }

        public static int ToLevel5(int score) => score switch
        {
            <= 0 => 0,
            <= 20 => 1,
            <= 40 => 2,
            <= 60 => 3,
            <= 80 => 4,
            _ => 5
        };

        public static string GetLevelName(int level5) => level5 switch
        {
            0 => "Not Learned",
            1 => "Beginner",
            2 => "Basic",
            3 => "Intermediate",
            4 => "Advanced",
            _ => "Expert"
        };

        public static (string whyItMatters, string plainExplanation, List<string> actionSteps, string verificationMethod) ExplainSkill(
            string skillName, int current5, int required5, string priority)
        {
            var s = (skillName ?? "").Trim();
            var low = s.ToLowerInvariant();
            string why = low switch
            {
                var k when k.Contains("javascript") || k == "js" => "JavaScript is essential for creating interactive frontend applications and connecting UI screens with backend APIs.",
                var k when k.Contains("react") => "React lets you build reusable, stateful user interfaces used in modern web engineering teams.",
                var k when k.Contains("sql") => "SQL powers reliable data storage, reporting queries, joins, and transactions across almost every production backend.",
                var k when k.Contains("c#") || k.Contains("asp.net") => "C# and ASP.NET Core are foundational for scalable enterprise web APIs, security, and backend architecture.",
                var k when k.Contains("python") => "Python is the primary language for data analysis, machine learning, scripting, and rapid backend development.",
                var k when k.Contains("dsa") || k.Contains("algorithm") => "Data Structures and Algorithms improve problem-solving speed, code efficiency, and technical interview readiness.",
                var k when k.Contains("system design") => "System Design teaches you how to structure caching, databases, APIs, and services that scale reliably.",
                var k when k.Contains("cloud") || k.Contains("aws") || k.Contains("azure") || k.Contains("docker") => "Cloud and deployment skills let you ship, monitor, and scale real software outside your local machine.",
                var k when k.Contains("git") => "Git & Version Control enable clean team collaboration, code review, branching, and safe releases.",
                var k when k.Contains("oop") => "Object-Oriented Programming helps you organize large codebases cleanly using encapsulation, interfaces, and design patterns.",
                var k when k.Contains("rest") || k.Contains("api") => "REST APIs are the standard bridge allowing web, mobile, and microservice systems to exchange data cleanly.",
                _ => $"{s} is a core competency expected for your target career role to deliver production-quality work independently."
            };

            int gap5 = Math.Max(0, required5 - current5);
            string plain = gap5 == 0
                ? $"You have already reached Level {required5}/5 ({GetLevelName(required5)}) expected for {s}."
                : current5 == 0
                    ? $"You haven't recorded verified progress in {s} yet. Start from Level 1 fundamentals to reach Level {required5}/5 ({GetLevelName(required5)})."
                    : $"You are currently at Level {current5}/5 ({GetLevelName(current5)}) and need Level {required5}/5 ({GetLevelName(required5)}) — a {gap5}-level growth target.";

            var steps = low switch
            {
                var k when k.Contains("javascript") => new List<string> { "Master variables, functions, arrays, and objects.", "Practice DOM manipulation and browser events.", "Learn asynchronous JavaScript, Promises, and fetch APIs.", "Build an interactive JavaScript mini-project." },
                var k when k.Contains("react") => new List<string> { "Learn JSX, components, and props.", "Manage interactive state with hooks (useState, useEffect).", "Connect React components to backend REST APIs.", "Build and deploy a multi-screen React dashboard." },
                var k when k.Contains("sql") => new List<string> { "Practice SELECT, WHERE, ORDER BY, and filtering.", "Master INNER/LEFT JOINs and GROUP BY aggregations.", "Learn primary/foreign keys, normalization, and indexing.", "Design a relational schema and run optimization queries." },
                var k when k.Contains("python") => new List<string> { "Master Python data types, loops, and functions.", "Work with lists, dictionaries, files, and error handling.", "Practice data libraries or API scripting modules.", "Build and document a working Python project." },
                var k when k.Contains("dsa") => new List<string> { "Master arrays, strings, hash maps, and two-pointers.", "Practice stacks, queues, linked lists, and recursion.", "Study trees, graphs, sorting, and time complexity.", "Solve 15 timed coding problems without hints." },
                _ => new List<string> { $"Review core {s} concepts and terminology.", $"Complete guided hands-on exercises using recommended {s} resources.", $"Apply {s} in a practical work plan task or mini-project.", $"Verify proficiency via assessment or mentor review." }
            };

            string verify = $"Complete a {s} diagnostic test and submit a practical work plan deliverable for Mentor verification.";
            return (why, plain, steps, verify);
        }

        public async Task<int> GetCareerReadinessScoreAsync(int studentProfileId, int careerRoleId)
        {
            var gaps = await _db.SkillGaps
                .Where(g => g.StudentProfileId == studentProfileId && g.CareerRoleId == careerRoleId)
                .Select(g => new { g.CurrentLevel, g.RequiredLevel, g.Priority })
                .ToListAsync();

            if (!gaps.Any())
            {
                var scores = await _db.StudentSkillScores
                    .Where(s => s.StudentProfileId == studentProfileId)
                    .ToDictionaryAsync(s => s.SkillId, s => s.Score);

                var reqs = await _db.CareerSkillRequirements
                    .Where(r => r.CareerRoleId == careerRoleId)
                    .ToListAsync();

                if (!reqs.Any()) return 0;
                double roWeighted = _scoringEngine.ComputeReadinessIndex(
                    reqs.Select(r => (scores.TryGetValue(r.SkillId, out var sc) ? sc : 0, r.RequiredLevel, r.Priority ?? "Medium")));
                return Math.Clamp((int)Math.Round(roWeighted), 0, 100);
            }

            double weighted = _scoringEngine.ComputeReadinessIndex(
                gaps.Select(g => (g.CurrentLevel, g.RequiredLevel, g.Priority ?? "Medium")));

            return Math.Clamp((int)Math.Round(weighted), 0, 100);
        }

        public async Task<ViewModels.WhatIfResponseModel> SimulateWhatIfAsync(
            int studentProfileId,
            int careerRoleId,
            Dictionary<int, int> simulatedScores)
        {
            var student = await _db.StudentProfiles
                .Include(s => s.SkillScores)
                .FirstOrDefaultAsync(s => s.Id == studentProfileId);

            var requirements = await _db.CareerSkillRequirements
                .Include(r => r.Skill)
                .Where(r => r.CareerRoleId == careerRoleId)
                .ToListAsync();

            var originalScore = await GetCareerReadinessScoreAsync(studentProfileId, careerRoleId);

            var gapItems = new List<ViewModels.WhatIfGapItem>();
            int totalRequired = 0;
            int totalProjected = 0;
            int criticalGapsCount = 0;

            foreach (var req in requirements)
            {
                var existing = student?.SkillScores.FirstOrDefault(s => s.SkillId == req.SkillId);
                int origLevel = existing?.Score ?? 0;
                int projLevel = simulatedScores.TryGetValue(req.SkillId, out int sim) ? sim : origLevel;

                // Clamp between 0 and 100
                projLevel = Math.Clamp(projLevel, 0, 100);

                int projGap = Math.Max(0, req.RequiredLevel - projLevel);
                if (projGap >= 25) criticalGapsCount++;

                totalRequired += req.RequiredLevel;
                totalProjected += Math.Min(req.RequiredLevel, projLevel);

                gapItems.Add(new ViewModels.WhatIfGapItem
                {
                    SkillId = req.SkillId,
                    SkillName = req.Skill?.Name ?? "Skill",
                    RequiredLevel = req.RequiredLevel,
                    OriginalLevel = origLevel,
                    ProjectedLevel = projLevel,
                    ProjectedGap = projGap,
                    Status = projGap == 0 ? "Target Met" : (projGap < 15 ? "Nearly Ready" : (projGap < 30 ? "Moderate Gap" : "Critical Gap"))
                });
            }

            int projectedScore = totalRequired > 0
                ? Math.Min(100, (int)((double)totalProjected / totalRequired * 100))
                : 0;

            bool isEligible = projectedScore >= 75 && criticalGapsCount == 0;
            string summary = isEligible
                ? "Eligible for Entry-Level Candidate Shortlisting"
                : (criticalGapsCount > 0
                    ? $"Pending {criticalGapsCount} critical skill requirements before role threshold."
                    : "Progressing well towards baseline competency.");

            return new ViewModels.WhatIfResponseModel
            {
                OriginalScore = originalScore,
                ProjectedScore = projectedScore,
                ScoreDelta = projectedScore - originalScore,
                IsEligible = isEligible,
                StatusSummary = summary,
                Gaps = gapItems.OrderByDescending(g => g.ProjectedGap).ToList()
            };
        }

        public async Task UpdateStudentRiskStatusAsync(int studentProfileId)
        {
            var profile = await _db.StudentProfiles
                .Include(s => s.AssessmentAttempts)
                .Include(s => s.SkillGaps)
                .FirstOrDefaultAsync(s => s.Id == studentProfileId);

            if (profile == null) return;

            int readinessScore = 0;
            if (profile.TargetCareerRoleId.HasValue)
            {
                readinessScore = await GetCareerReadinessScoreAsync(profile.Id, profile.TargetCareerRoleId.Value);
            }

            var daysSinceActive = profile.LastActiveAt.HasValue
                ? (DateTime.UtcNow - profile.LastActiveAt.Value).TotalDays
                : 30;

            var criticalGaps = profile.SkillGaps.Count(g => g.GapCategory == "Critical");

            if (!profile.TargetCareerRoleId.HasValue)
            {
                profile.IsAtRisk = true;
                profile.RiskCategory = "CareerUncertain";
                profile.RiskNotes = "Student has not selected a target career profile. Needs foundational career counselling.";
            }
            else if (daysSinceActive > 14)
            {
                profile.IsAtRisk = true;
                profile.RiskCategory = "StalledActivity";
                profile.RiskNotes = $"Student inactive for {(int)daysSinceActive} days. Potential disengagement detected.";
            }
            else if (readinessScore < 45 || criticalGaps >= 3)
            {
                profile.IsAtRisk = true;
                profile.RiskCategory = "HighSkillGap";
                profile.RiskNotes = $"Readiness is {readinessScore}% with {criticalGaps} critical blockers. Needs targeted roadmap guidance.";
            }
            else
            {
                profile.IsAtRisk = false;
                profile.RiskCategory = "Normal";
                profile.RiskNotes = null;
            }

            profile.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }
    }
}
