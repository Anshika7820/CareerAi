using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CareerAI.Models
{
    public class Assessment
    {
        public int Id { get; set; }

        [Required]
        [StringLength(200)]
        public string Title { get; set; } = string.Empty;

        [StringLength(1000)]
        public string? Description { get; set; }

        public int? CareerRoleId { get; set; }

        [StringLength(50)]
        public string Category { get; set; } = "Technical"; // Technical, Aptitude, Behavioral, Cognitive, RIASEC

        [StringLength(50)]
        public string Difficulty { get; set; } = "Intermediate"; // Beginner, Intermediate, Advanced

        public int DurationMinutes { get; set; } = 30;

        public bool IsActive { get; set; } = true;

        // Navigation
        [ForeignKey("CareerRoleId")]
        public CareerRole? CareerRole { get; set; }

        public ICollection<Question> Questions { get; set; } = new List<Question>();
        public ICollection<AssessmentAttempt> Attempts { get; set; } = new List<AssessmentAttempt>();
    }

    public class Question
    {
        public int Id { get; set; }

        public int AssessmentId { get; set; }

        public int? SkillId { get; set; }

        [Required]
        [StringLength(2000)]
        public string QuestionText { get; set; } = string.Empty;

        [StringLength(50)]
        public string QuestionType { get; set; } = "MCQ"; // MCQ, OutputPrediction, CodeChallenge

        [StringLength(4000)]
        public string? CodeSnippet { get; set; } // Provided starter code or snippet to debug

        [StringLength(1000)]
        public string? ExpectedOutput { get; set; } // Expected stdout for output prediction

        [StringLength(50)]
        public string Difficulty { get; set; } = "Medium"; // Easy, Medium, Hard

        public int Points { get; set; } = 1;

        public int OrderIndex { get; set; }

        // Navigation
        [ForeignKey("AssessmentId")]
        public Assessment Assessment { get; set; } = null!;

        [ForeignKey("SkillId")]
        public Skill? Skill { get; set; }

        public ICollection<QuestionOption> Options { get; set; } = new List<QuestionOption>();
        public ICollection<QuestionTestCase> TestCases { get; set; } = new List<QuestionTestCase>();
        public ICollection<AssessmentAnswer> Answers { get; set; } = new List<AssessmentAnswer>();
    }

    public class QuestionOption
    {
        public int Id { get; set; }

        public int QuestionId { get; set; }

        [Required]
        [StringLength(500)]
        public string OptionText { get; set; } = string.Empty;

        public bool IsCorrect { get; set; } = false;

        public int OrderIndex { get; set; }

        // Navigation
        [ForeignKey("QuestionId")]
        public Question Question { get; set; } = null!;
    }

    public class QuestionTestCase
    {
        public int Id { get; set; }

        public int QuestionId { get; set; }

        [StringLength(1000)]
        public string Input { get; set; } = string.Empty;

        [Required]
        [StringLength(1000)]
        public string ExpectedOutput { get; set; } = string.Empty;

        public bool IsHidden { get; set; } = false;

        [ForeignKey("QuestionId")]
        public Question Question { get; set; } = null!;
    }

    public class AssessmentAttempt
    {
        public int Id { get; set; }

        public int StudentProfileId { get; set; }

        public int AssessmentId { get; set; }

        public DateTime StartedAt { get; set; } = DateTime.UtcNow;

        public DateTime? CompletedAt { get; set; }

        public int? Score { get; set; } // Percentage 0-100

        public int? TotalQuestions { get; set; }

        public int? CorrectAnswers { get; set; }

        public bool IsCompleted { get; set; } = false;

        // Navigation
        [ForeignKey("StudentProfileId")]
        public StudentProfile StudentProfile { get; set; } = null!;

        [ForeignKey("AssessmentId")]
        public Assessment Assessment { get; set; } = null!;

        public ICollection<AssessmentAnswer> Answers { get; set; } = new List<AssessmentAnswer>();
    }

    public class AssessmentAnswer
    {
        public int Id { get; set; }

        public int AttemptId { get; set; }

        public int QuestionId { get; set; }

        public int? SelectedOptionId { get; set; }

        [StringLength(4000)]
        public string? SubmittedCode { get; set; }

        [StringLength(1000)]
        public string? SubmittedOutput { get; set; }

        public int? ExecutionTimeMs { get; set; }

        public bool IsCorrect { get; set; } = false;

        // Navigation
        [ForeignKey("AttemptId")]
        public AssessmentAttempt Attempt { get; set; } = null!;

        [ForeignKey("QuestionId")]
        public Question Question { get; set; } = null!;

        [ForeignKey("SelectedOptionId")]
        public QuestionOption? SelectedOption { get; set; }
    }
}
