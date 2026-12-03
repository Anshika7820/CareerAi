using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CareerAI.Models
{
    public class MentorProfile
    {
        public int Id { get; set; }

        [Required]
        public string UserId { get; set; } = string.Empty;

        [StringLength(200)]
        public string? Company { get; set; }

        [StringLength(100)]
        public string? JobTitle { get; set; }

        public int YearsOfExperience { get; set; }

        [StringLength(1000)]
        public string? Bio { get; set; }

        [StringLength(500)]
        public string? Expertise { get; set; } // comma-separated skill names

        [StringLength(200)]
        public string? LinkedIn { get; set; }

        public bool IsAvailable { get; set; } = true;

        public bool IsApproved { get; set; } = false;

        public double Rating { get; set; } = 0.0;

        public int TotalSessions { get; set; } = 0;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        // Navigation
        [ForeignKey("UserId")]
        public ApplicationUser User { get; set; } = null!;

        public ICollection<MentorshipRequest> MentorshipRequests { get; set; } = new List<MentorshipRequest>();
        public ICollection<MentorSession> Sessions { get; set; } = new List<MentorSession>();
    }
}
