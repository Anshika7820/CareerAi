using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CareerAI.Models
{
    public class LearningResource
    {
        public int Id { get; set; }

        [Required]
        [StringLength(200)]
        public string Title { get; set; } = string.Empty;

        [StringLength(1000)]
        public string? Description { get; set; }

        [StringLength(500)]
        public string? Url { get; set; }

        [StringLength(50)]
        public string ResourceType { get; set; } = "Course"; // Course, Video, Article, Documentation, Practice, Project

        [StringLength(50)]
        public string Difficulty { get; set; } = "Beginner"; // Beginner, Intermediate, Advanced

        public int EstimatedHours { get; set; } = 1;

        [StringLength(200)]
        public string? Provider { get; set; } // Coursera, YouTube, Udemy, etc.

        public bool IsFree { get; set; } = true;

        // Free, Paid, Freemium, Free Audit, Subscription Required, Price Not Verified
        [StringLength(40)]
        public string PricingType { get; set; } = "Price Not Verified";

        public decimal? PriceAmount { get; set; }

        [StringLength(10)]
        public string? PriceCurrency { get; set; }

        [StringLength(80)]
        public string? Category { get; set; }

        public bool? HasCertificate { get; set; }

        [StringLength(40)]
        public string? Language { get; set; } = "English";

        public int? TargetCareerRoleId { get; set; }

        [StringLength(80)]
        public string? AddedByUserId { get; set; }

        [StringLength(30)]
        public string AddedByRole { get; set; } = "System"; // System, Admin, Mentor

        public DateTime? LastVerifiedAt { get; set; }

        public bool IsActive { get; set; } = true;

        // Navigation
        public ICollection<ResourceSkillMapping> SkillMappings { get; set; } = new List<ResourceSkillMapping>();
        public ICollection<StudentResourceProgress> StudentProgress { get; set; } = new List<StudentResourceProgress>();
        public ICollection<MentorResourceAssignment> MentorAssignments { get; set; } = new List<MentorResourceAssignment>();
    }

    public class MentorResourceAssignment
    {
        public int Id { get; set; }

        public int MentorProfileId { get; set; }

        public int StudentProfileId { get; set; }

        public int LearningResourceId { get; set; }

        public int? SkillId { get; set; }

        [StringLength(500)]
        public string? MentorNote { get; set; }

        [StringLength(30)]
        public string Status { get; set; } = "Assigned"; // Assigned, InProgress, Completed

        public DateTime AssignedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("MentorProfileId")]
        public MentorProfile MentorProfile { get; set; } = null!;

        [ForeignKey("StudentProfileId")]
        public StudentProfile StudentProfile { get; set; } = null!;

        [ForeignKey("LearningResourceId")]
        public LearningResource LearningResource { get; set; } = null!;

        [ForeignKey("SkillId")]
        public Skill? Skill { get; set; }
    }

    public class ResourceSkillMapping
    {
        public int Id { get; set; }

        public int LearningResourceId { get; set; }

        public int SkillId { get; set; }

        // Navigation
        [ForeignKey("LearningResourceId")]
        public LearningResource LearningResource { get; set; } = null!;

        [ForeignKey("SkillId")]
        public Skill Skill { get; set; } = null!;
    }

    public class StudentResourceProgress
    {
        public int Id { get; set; }

        public int StudentProfileId { get; set; }

        public int LearningResourceId { get; set; }

        [StringLength(50)]
        public string Status { get; set; } = "NotStarted"; // NotStarted, InProgress, Completed

        public int ProgressPercent { get; set; } = 0;

        public DateTime? StartedAt { get; set; }

        public DateTime? CompletedAt { get; set; }

        // Navigation
        [ForeignKey("StudentProfileId")]
        public StudentProfile StudentProfile { get; set; } = null!;

        [ForeignKey("LearningResourceId")]
        public LearningResource LearningResource { get; set; } = null!;
    }
}
