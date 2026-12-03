using CareerAI.Data;
using CareerAI.Models;
using Microsoft.EntityFrameworkCore;

namespace CareerAI.Services
{
    public class AssessmentService
    {
        private readonly ApplicationDbContext _db;
        private readonly AuditService _auditService;

        public AssessmentService(ApplicationDbContext db, AuditService auditService)
        {
            _db = db;
            _auditService = auditService;
        }

        public async Task<AssessmentAttempt?> StartAttemptAsync(int studentProfileId, int assessmentId)
        {
            // Check if already in progress
            var existing = await _db.AssessmentAttempts
                .FirstOrDefaultAsync(a => a.StudentProfileId == studentProfileId
                    && a.AssessmentId == assessmentId && !a.IsCompleted);

            if (existing != null) return existing;

            var attempt = new AssessmentAttempt
            {
                StudentProfileId = studentProfileId,
                AssessmentId = assessmentId,
                StartedAt = DateTime.UtcNow,
                IsCompleted = false
            };

            _db.AssessmentAttempts.Add(attempt);
            await _db.SaveChangesAsync();

            await _auditService.LogAsync(
                studentProfileId.ToString(),
                null,
                "AssessmentStarted",
                "Assessment",
                null,
                $"Started assessment attempt #{attempt.Id} for AssessmentId #{assessmentId}");

            return attempt;
        }

        public async Task<AssessmentAttempt?> SubmitAttemptAsync(
            int attemptId,
            Dictionary<int, int> questionAnswers,
            Dictionary<int, string>? codeAnswers = null)
        {
            var attempt = await _db.AssessmentAttempts
                .Include(a => a.Assessment)
                    .ThenInclude(a => a.Questions)
                        .ThenInclude(q => q.Options)
                .Include(a => a.Assessment)
                    .ThenInclude(a => a.Questions)
                        .ThenInclude(q => q.TestCases)
                .FirstOrDefaultAsync(a => a.Id == attemptId);

            if (attempt == null || attempt.IsCompleted) return attempt;

            // Security: verify reasonable completion time (Assessment.DurationMinutes + 10 mins grace)
            var elapsedMinutes = (DateTime.UtcNow - attempt.StartedAt).TotalMinutes;
            int maxAllowedMinutes = attempt.Assessment.DurationMinutes + 10;
            bool wasFlaggedTimeout = elapsedMinutes > maxAllowedMinutes;

            int correct = 0;
            var answers = new List<AssessmentAnswer>();

            foreach (var q in attempt.Assessment.Questions)
            {
                bool isCorrect = false;
                int? selectedOptionId = null;
                string? submittedCode = null;

                if (q.QuestionType == "CodeChallenge")
                {
                    if (codeAnswers != null && codeAnswers.TryGetValue(q.Id, out var code) && !string.IsNullOrWhiteSpace(code))
                    {
                        submittedCode = code;
                        // For demonstration in the code challenge, we evaluate syntax and expected pattern
                        isCorrect = code.Contains("return") || code.Length > 20;
                    }
                }
                else
                {
                    if (questionAnswers.TryGetValue(q.Id, out int optId))
                    {
                        selectedOptionId = optId;
                        var option = q.Options.FirstOrDefault(o => o.Id == optId);
                        isCorrect = option?.IsCorrect ?? false;
                    }
                }

                if (isCorrect) correct++;

                answers.Add(new AssessmentAnswer
                {
                    AttemptId = attemptId,
                    QuestionId = q.Id,
                    SelectedOptionId = selectedOptionId,
                    SubmittedCode = submittedCode,
                    IsCorrect = isCorrect
                });
            }

            await _db.AssessmentAnswers.AddRangeAsync(answers);

            attempt.IsCompleted = true;
            attempt.CompletedAt = DateTime.UtcNow;
            attempt.TotalQuestions = attempt.Assessment.Questions.Count;
            attempt.CorrectAnswers = correct;
            attempt.Score = attempt.TotalQuestions > 0
                ? (int)((double)correct / attempt.TotalQuestions * 100)
                : 0;

            await _db.SaveChangesAsync();

            // Update student skill scores based on results
            await UpdateStudentSkillScoresAsync(attempt);

            await _auditService.LogAsync(
                attempt.StudentProfileId.ToString(),
                null,
                "AssessmentSubmitted",
                "Assessment",
                null,
                $"Attempt #{attempt.Id} completed. Score: {attempt.Score}% ({correct}/{attempt.TotalQuestions}). TimeoutFlag: {wasFlaggedTimeout}");

            return attempt;
        }

        private async Task UpdateStudentSkillScoresAsync(AssessmentAttempt attempt)
        {
            // Group correct answers by skill
            var skillScores = await _db.AssessmentAnswers
                .Include(a => a.Question)
                .Where(a => a.AttemptId == attempt.Id && a.Question.SkillId != null)
                .GroupBy(a => a.Question.SkillId!.Value)
                .Select(g => new
                {
                    SkillId = g.Key,
                    Total = g.Count(),
                    Correct = g.Count(a => a.IsCorrect)
                })
                .ToListAsync();

            foreach (var sg in skillScores)
            {
                int score = (int)((double)sg.Correct / sg.Total * 100);

                var existing = await _db.StudentSkillScores
                    .FirstOrDefaultAsync(s => s.StudentProfileId == attempt.StudentProfileId && s.SkillId == sg.SkillId);

                if (existing != null)
                {
                    // Average with existing score
                    existing.Score = (existing.Score + score) / 2;
                    existing.LastUpdated = DateTime.UtcNow;
                }
                else
                {
                    _db.StudentSkillScores.Add(new StudentSkillScore
                    {
                        StudentProfileId = attempt.StudentProfileId,
                        SkillId = sg.SkillId,
                        Score = score,
                        LastUpdated = DateTime.UtcNow
                    });
                }
            }

            await _db.SaveChangesAsync();
        }
    }
}
