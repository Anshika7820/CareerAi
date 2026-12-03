using System.ComponentModel.DataAnnotations;

namespace CareerAI.Models
{
    public class Skill
    {
        public int Id { get; set; }

        [Required]
        [StringLength(100)]
        public string Name { get; set; } = string.Empty;

        [StringLength(500)]
        public string? Description { get; set; }

        [StringLength(50)]
        public string? Category { get; set; } // Technical, Aptitude, Behavioral

        [StringLength(50)]
        public string? Icon { get; set; }

        public bool IsActive { get; set; } = true;

        // Navigation
        public ICollection<CareerSkillRequirement> CareerRequirements { get; set; } = new List<CareerSkillRequirement>();
        public ICollection<StudentSkillScore> StudentScores { get; set; } = new List<StudentSkillScore>();
        public ICollection<SkillGap> SkillGaps { get; set; } = new List<SkillGap>();
        public ICollection<ResourceSkillMapping> ResourceMappings { get; set; } = new List<ResourceSkillMapping>();
        public ICollection<Question> Questions { get; set; } = new List<Question>();
    }
}
