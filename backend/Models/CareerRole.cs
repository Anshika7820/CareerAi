using System.ComponentModel.DataAnnotations;

namespace CareerAI.Models
{
    public class CareerRole
    {
        public int Id { get; set; }

        [Required]
        [StringLength(100)]
        public string Title { get; set; } = string.Empty;

        [StringLength(1000)]
        public string? Description { get; set; }

        [StringLength(50)]
        public string? Icon { get; set; } // FontAwesome class

        [StringLength(50)]
        public string? DemandLevel { get; set; } // High, Medium, Low

        [StringLength(50)]
        public string? AverageSalary { get; set; }

        public bool IsActive { get; set; } = true;

        // Navigation
        public ICollection<CareerSkillRequirement> SkillRequirements { get; set; } = new List<CareerSkillRequirement>();
        public ICollection<StudentProfile> Students { get; set; } = new List<StudentProfile>();
        public ICollection<Assessment> Assessments { get; set; } = new List<Assessment>();
    }
}
