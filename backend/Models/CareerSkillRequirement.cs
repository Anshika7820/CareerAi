using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CareerAI.Models
{
    public class CareerSkillRequirement
    {
        public int Id { get; set; }

        public int CareerRoleId { get; set; }

        public int SkillId { get; set; }

        [Range(0, 100)]
        public int RequiredLevel { get; set; } // 0-100

        [StringLength(50)]
        public string Priority { get; set; } = "High"; // High, Medium, Low

        // Navigation
        [ForeignKey("CareerRoleId")]
        public CareerRole CareerRole { get; set; } = null!;

        [ForeignKey("SkillId")]
        public Skill Skill { get; set; } = null!;
    }
}
