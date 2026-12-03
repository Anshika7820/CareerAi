using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CareerAI.Models
{
    public class StudentProfile
    {
        public int Id { get; set; }

        [Required]
        public string UserId { get; set; } = string.Empty;

        [StringLength(200)]
        public string? University { get; set; }

        [StringLength(100)]
        public string? Degree { get; set; }

        [StringLength(100)]
        public string? Branch { get; set; }

        public int? GraduationYear { get; set; }

        [Range(0, 10)]
        public decimal? CGPA { get; set; }

        [StringLength(500)]
        public string? Bio { get; set; }

        [StringLength(500)]
        public string? Interests { get; set; }

        [StringLength(500)]
        public string? Projects { get; set; }

        [StringLength(500)]
        public string? Certifications { get; set; }

        public int? TargetCareerRoleId { get; set; }

        public bool IsAtRisk { get; set; } = false;

        [StringLength(50)]
        public string RiskCategory { get; set; } = "Normal"; // Normal, HighSkillGap, StalledActivity, CareerUncertain

        [StringLength(1000)]
        public string? RiskNotes { get; set; }

        public DateTime? LastActiveAt { get; set; } = DateTime.UtcNow;

        [StringLength(50)]
        public string? RiasecProfile { get; set; } // e.g., "Investigative-Realistic"

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        // Navigation
        [ForeignKey("UserId")]
        public ApplicationUser User { get; set; } = null!;

        [ForeignKey("TargetCareerRoleId")]
        public CareerRole? TargetCareerRole { get; set; }

        public ICollection<AssessmentAttempt> AssessmentAttempts { get; set; } = new List<AssessmentAttempt>();
        public ICollection<StudentSkillScore> SkillScores { get; set; } = new List<StudentSkillScore>();
        public ICollection<SkillGap> SkillGaps { get; set; } = new List<SkillGap>();
        public ICollection<MentorshipRequest> MentorshipRequests { get; set; } = new List<MentorshipRequest>();
        public ICollection<StudentResourceProgress> ResourceProgress { get; set; } = new List<StudentResourceProgress>();
    }
}
