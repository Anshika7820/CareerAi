using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CareerAI.Models
{
    public class StudentSkillScore
    {
        public int Id { get; set; }

        public int StudentProfileId { get; set; }

        public int SkillId { get; set; }

        [Range(0, 100)]
        public int Score { get; set; } // 0-100 (combined skill score)

        [Range(0, 100)]
        public int AssessmentScore { get; set; } // 0-100 from subject MCQ assessments

        [Range(0, 100)]
        public int ResumeScore { get; set; } // 0-100 from resume analyzer evidence

        // SelfReported, ResumeExtracted, AssessmentVerified, ProjectDemonstrated, MentorVerified
        [StringLength(40)]
        public string EvidenceSource { get; set; } = "AssessmentVerified";

        [StringLength(300)]
        public string? VerificationNote { get; set; }

        public DateTime LastUpdated { get; set; } = DateTime.UtcNow;

        // Navigation
        [ForeignKey("StudentProfileId")]
        public StudentProfile StudentProfile { get; set; } = null!;

        [ForeignKey("SkillId")]
        public Skill Skill { get; set; } = null!;
    }

    public class SkillGap
    {
        public int Id { get; set; }

        public int StudentProfileId { get; set; }

        public int SkillId { get; set; }

        public int CareerRoleId { get; set; }

        public int CurrentLevel { get; set; }

        public int RequiredLevel { get; set; }

        public int GapSize { get; set; } // RequiredLevel - CurrentLevel

        [StringLength(50)]
        public string GapCategory { get; set; } = ""; // Ready, Minor, Moderate, Critical

        [StringLength(50)]
        public string Priority { get; set; } = "Medium"; // High, Medium, Low

        public DateTime CalculatedAt { get; set; } = DateTime.UtcNow;

        // Navigation
        [ForeignKey("StudentProfileId")]
        public StudentProfile StudentProfile { get; set; } = null!;

        [ForeignKey("SkillId")]
        public Skill Skill { get; set; } = null!;

        [ForeignKey("CareerRoleId")]
        public CareerRole CareerRole { get; set; } = null!;
    }
}
