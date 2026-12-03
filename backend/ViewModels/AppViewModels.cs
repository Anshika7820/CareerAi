using CareerAI.Models;

namespace CareerAI.ViewModels
{
    public class StudentDashboardViewModel
    {
        public StudentProfile StudentProfile { get; set; } = null!;
        public ApplicationUser User { get; set; } = null!;
        public CareerRole? TargetCareer { get; set; }
        public int CareerReadinessScore { get; set; }
        public List<StudentSkillScore> SkillScores { get; set; } = new();
        public List<SkillGap> TopGaps { get; set; } = new();
        public List<AssessmentAttempt> RecentAttempts { get; set; } = new();
        public List<LearningResource> RecommendedResources { get; set; } = new();
        public List<Notification> Notifications { get; set; } = new();
        public int TotalAssessmentsTaken { get; set; }
        public int CompletedResources { get; set; }
        public int TotalResources { get; set; }
        public int LearningProgressPercent { get; set; }
        public int PendingMentorshipRequests { get; set; }
    }

    public class SkillGapDashboardViewModel
    {
        public StudentProfile StudentProfile { get; set; } = null!;
        public CareerRole CareerRole { get; set; } = null!;
        public List<SkillGapItem> GapItems { get; set; } = new();
        public int CareerReadinessScore { get; set; }
        public int TotalSkills { get; set; }
        public int ReadySkills { get; set; }
        public int CriticalGaps { get; set; }
        public int MinorGaps { get; set; }
    }

    public class SkillGapItem
    {
        public int SkillId { get; set; }
        public string SkillName { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public int CurrentLevel { get; set; }
        public int RequiredLevel { get; set; }
        public int GapSize { get; set; }
        public string GapCategory { get; set; } = string.Empty;
        public string Priority { get; set; } = string.Empty;
    }

    public class AssessmentViewModel
    {
        public Assessment Assessment { get; set; } = null!;
        public AssessmentAttempt Attempt { get; set; } = null!;
        public List<Question> Questions { get; set; } = new();
        public int CurrentQuestionIndex { get; set; }
        public Dictionary<int, int> SavedAnswers { get; set; } = new();
    }

    public class AssessmentResultViewModel
    {
        public AssessmentAttempt Attempt { get; set; } = null!;
        public Assessment Assessment { get; set; } = null!;
        public List<QuestionResultItem> QuestionResults { get; set; } = new();
        public List<string> Strengths { get; set; } = new();
        public List<string> WeakAreas { get; set; } = new();
        public Dictionary<string, int> SkillScores { get; set; } = new();
    }

    public class QuestionResultItem
    {
        public Question Question { get; set; } = null!;
        public QuestionOption? SelectedOption { get; set; }
        public QuestionOption? CorrectOption { get; set; }
        public bool IsCorrect { get; set; }
    }

    public class LearningPathViewModel
    {
        public StudentProfile StudentProfile { get; set; } = null!;
        public CareerRole? CareerRole { get; set; }
        public List<LearningPhase> Phases { get; set; } = new();
        public int OverallProgressPercent { get; set; }
    }

    public class LearningPhase
    {
        public int PhaseNumber { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<ResourceProgressItem> Resources { get; set; } = new();
        public int ProgressPercent { get; set; }
        public bool IsCompleted => ProgressPercent >= 100;
        public bool IsLocked { get; set; } = false;
    }

    public class ResourceProgressItem
    {
        public LearningResource Resource { get; set; } = null!;
        public StudentResourceProgress? Progress { get; set; }
        public string Status => Progress?.Status ?? "NotStarted";
        public int ProgressPercent => Progress?.ProgressPercent ?? 0;
    }

    public class MentorSearchViewModel
    {
        public List<MentorCardViewModel> Mentors { get; set; } = new();
        public string? SearchSkill { get; set; }
        public string? SearchQuery { get; set; }
        public List<string> AvailableSkills { get; set; } = new();
    }

    public class MentorCardViewModel
    {
        public MentorProfile Mentor { get; set; } = null!;
        public ApplicationUser User { get; set; } = null!;
        public bool HasPendingRequest { get; set; }
    }

    public class MentorDashboardViewModel
    {
        public MentorProfile MentorProfile { get; set; } = null!;
        public ApplicationUser User { get; set; } = null!;
        public List<MentorshipRequest> PendingRequests { get; set; } = new();
        public List<MentorshipRequest> ActiveRequests { get; set; } = new();
        public List<MentorSession> UpcomingSessions { get; set; } = new();
        public int TotalStudents { get; set; }
        public int TotalSessions { get; set; }
        public int PendingRequestsCount { get; set; }
    }

    public class AdminDashboardViewModel
    {
        public int TotalStudents { get; set; }
        public int TotalMentors { get; set; }
        public int TotalAssessments { get; set; }
        public int TotalMentorshipRequests { get; set; }
        public int PendingMentorApprovals { get; set; }
        public Dictionary<string, int> StudentsByCareer { get; set; } = new();
        public Dictionary<string, int> TopSkillGaps { get; set; } = new();
        public List<ApplicationUser> RecentUsers { get; set; } = new();
    }

    public class WhatIfRequestModel
    {
        public int StudentProfileId { get; set; }
        public int CareerRoleId { get; set; }
        public Dictionary<int, int> SimulatedScores { get; set; } = new();
    }

    public class CodeRunRequest
    {
        public int QuestionId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string? Input { get; set; }
        public string? Language { get; set; }
    }

    public class WhatIfResponseModel
    {
        public int OriginalScore { get; set; }
        public int ProjectedScore { get; set; }
        public int ScoreDelta { get; set; }
        public bool IsEligible { get; set; }
        public string StatusSummary { get; set; } = string.Empty;
        public List<WhatIfGapItem> Gaps { get; set; } = new();
    }

    public class WhatIfGapItem
    {
        public int SkillId { get; set; }
        public string SkillName { get; set; } = string.Empty;
        public int RequiredLevel { get; set; }
        public int OriginalLevel { get; set; }
        public int ProjectedLevel { get; set; }
        public int ProjectedGap { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    public class CounsellorDashboardViewModel
    {
        public int TotalStudents { get; set; }
        public int AtRiskStudentsCount { get; set; }
        public int StalledStudentsCount { get; set; }
        public double AverageReadinessScore { get; set; }
        public List<StudentRiskCardViewModel> AtRiskStudents { get; set; } = new();
        public List<StudentRiskCardViewModel> AllStudents { get; set; } = new();
        public Dictionary<string, int> CareerDistribution { get; set; } = new();
    }

    public class StudentRiskCardViewModel
    {
        public int ProfileId { get; set; }
        public string UserId { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string University { get; set; } = string.Empty;
        public string TargetCareer { get; set; } = string.Empty;
        public int TargetCareerId { get; set; }
        public int ReadinessScore { get; set; }
        public bool IsAtRisk { get; set; }
        public string RiskCategory { get; set; } = "Normal";
        public string? RiskNotes { get; set; }
        public DateTime? LastActiveAt { get; set; }
        public List<string> CriticalBlockers { get; set; } = new();
    }
}
