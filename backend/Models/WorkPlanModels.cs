using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CareerAI.Models
{
    public class WorkPlan
    {
        public int Id { get; set; }

        public int StudentProfileId { get; set; }

        public int? CareerRoleId { get; set; }

        [Required]
        [StringLength(200)]
        public string Title { get; set; } = "30-Day Personalized Career Work Plan";

        public int TotalDays { get; set; } = 30;

        public int CurrentDay { get; set; } = 1;

        public int DailyHours { get; set; } = 2;

        public int OverallProgress { get; set; } = 0;

        [StringLength(40)]
        public string Status { get; set; } = "Active"; // Active, Completed

        [StringLength(40)]
        public string CreatedByRole { get; set; } = "System"; // System, Mentor

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("StudentProfileId")]
        public StudentProfile StudentProfile { get; set; } = null!;

        [ForeignKey("CareerRoleId")]
        public CareerRole? CareerRole { get; set; }

        public ICollection<WorkPlanDay> Days { get; set; } = new List<WorkPlanDay>();
    }

    public class WorkPlanDay
    {
        public int Id { get; set; }

        public int WorkPlanId { get; set; }

        public int DayNumber { get; set; }

        [Required]
        [StringLength(200)]
        public string Title { get; set; } = string.Empty;

        [StringLength(500)]
        public string? Objective { get; set; }

        public int EstimatedMinutes { get; set; } = 120;

        [StringLength(40)]
        public string Status { get; set; } = "Locked"; // Locked, Available, In Progress, Completed

        public DateTime? UnlockedAt { get; set; }

        public DateTime? CompletedAt { get; set; }

        [ForeignKey("WorkPlanId")]
        public WorkPlan WorkPlan { get; set; } = null!;

        public ICollection<WorkPlanTask> Tasks { get; set; } = new List<WorkPlanTask>();
    }

    public class WorkPlanTask
    {
        public int Id { get; set; }

        public int WorkPlanDayId { get; set; }

        public int OrderIndex { get; set; } = 1;

        [Required]
        [StringLength(250)]
        public string Title { get; set; } = string.Empty;

        [StringLength(800)]
        public string? Description { get; set; }

        public int EstimatedMinutes { get; set; } = 30;

        [StringLength(30)]
        public string Priority { get; set; } = "Medium"; // High, Medium, Low

        [StringLength(40)]
        public string TaskType { get; set; } = "Learning"; // Learning, Practice, Assessment, Project

        [StringLength(200)]
        public string? ResourceTitle { get; set; }

        [StringLength(400)]
        public string? ResourceUrl { get; set; }

        public bool RequiresSubmission { get; set; } = false;

        [StringLength(500)]
        public string? SubmissionUrl { get; set; }

        [StringLength(1000)]
        public string? SubmissionNotes { get; set; }

        [StringLength(1000)]
        public string? MentorFeedback { get; set; }

        // Locked, Available, In Progress, Submitted, Approved, Needs Revision, Skipped, Rescheduled
        [StringLength(40)]
        public string Status { get; set; } = "Locked";

        [StringLength(40)]
        public string? DueDate { get; set; }

        [StringLength(80)]
        public string? SkillName { get; set; }

        [StringLength(120)]
        public string? AssignedBy { get; set; } // System | Mentor: <Name>

        public DateTime? CompletedAt { get; set; }

        [ForeignKey("WorkPlanDayId")]
        public WorkPlanDay WorkPlanDay { get; set; } = null!;
    }

    public class WorkPlanTemplate
    {
        public int Id { get; set; }

        public int? CareerRoleId { get; set; }

        [Required]
        [StringLength(200)]
        public string Title { get; set; } = string.Empty;

        [StringLength(120)]
        public string CareerName { get; set; } = "Full Stack Developer";

        public int DurationDays { get; set; } = 30;

        public int DailyMinutes { get; set; } = 120;

        [StringLength(600)]
        public string? Summary { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
