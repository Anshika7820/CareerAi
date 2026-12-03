using CareerAI.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CareerAI.Data
{
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options) { }

        public DbSet<StudentProfile> StudentProfiles { get; set; }
        public DbSet<MentorProfile> MentorProfiles { get; set; }
        public DbSet<CareerRole> CareerRoles { get; set; }
        public DbSet<Skill> Skills { get; set; }
        public DbSet<CareerSkillRequirement> CareerSkillRequirements { get; set; }
        public DbSet<Assessment> Assessments { get; set; }
        public DbSet<Question> Questions { get; set; }
        public DbSet<QuestionOption> QuestionOptions { get; set; }
        public DbSet<AssessmentAttempt> AssessmentAttempts { get; set; }
        public DbSet<AssessmentAnswer> AssessmentAnswers { get; set; }
        public DbSet<StudentSkillScore> StudentSkillScores { get; set; }
        public DbSet<SkillGap> SkillGaps { get; set; }
        public DbSet<LearningResource> LearningResources { get; set; }
        public DbSet<ResourceSkillMapping> ResourceSkillMappings { get; set; }
        public DbSet<StudentResourceProgress> StudentResourceProgress { get; set; }
        public DbSet<MentorResourceAssignment> MentorResourceAssignments { get; set; }
        public DbSet<MentorshipRequest> MentorshipRequests { get; set; }
        public DbSet<MentorSession> MentorSessions { get; set; }
        public DbSet<Notification> Notifications { get; set; }
        public DbSet<MentorshipConversation> MentorshipConversations { get; set; }
        public DbSet<ChatMessage> ChatMessages { get; set; }
        public DbSet<SessionProposal> SessionProposals { get; set; }
        public DbSet<MentorFeedback> MentorFeedbacks { get; set; }
        public DbSet<Announcement> Announcements { get; set; }
        public DbSet<PaymentTransaction> PaymentTransactions { get; set; }
        public DbSet<WorkPlan> WorkPlans { get; set; }
        public DbSet<WorkPlanDay> WorkPlanDays { get; set; }
        public DbSet<WorkPlanTask> WorkPlanTasks { get; set; }
        public DbSet<WorkPlanTemplate> WorkPlanTemplates { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }
        public DbSet<QuestionTestCase> QuestionTestCases { get; set; }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            // CareerSkillRequirement unique index
            builder.Entity<CareerSkillRequirement>()
                .HasIndex(x => new { x.CareerRoleId, x.SkillId })
                .IsUnique();

            // StudentSkillScore unique index
            builder.Entity<StudentSkillScore>()
                .HasIndex(x => new { x.StudentProfileId, x.SkillId })
                .IsUnique();

            // SkillGap composite index
            builder.Entity<SkillGap>()
                .HasIndex(x => new { x.StudentProfileId, x.SkillId, x.CareerRoleId })
                .IsUnique();

            // StudentResourceProgress unique
            builder.Entity<StudentResourceProgress>()
                .HasIndex(x => new { x.StudentProfileId, x.LearningResourceId })
                .IsUnique();

            // Prevent cascade delete issues
            builder.Entity<MentorSession>()
                .HasOne(s => s.MentorshipRequest)
                .WithMany(r => r.Sessions)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<AssessmentAnswer>()
                .HasOne(a => a.SelectedOption)
                .WithMany()
                .OnDelete(DeleteBehavior.NoAction);

            builder.Entity<SkillGap>()
                .HasOne(g => g.CareerRole)
                .WithMany()
                .OnDelete(DeleteBehavior.NoAction);

            builder.Entity<StudentProfile>()
                .HasOne(s => s.TargetCareerRole)
                .WithMany(c => c.Students)
                .OnDelete(DeleteBehavior.NoAction);

            builder.Entity<Notification>()
                .HasIndex(n => new { n.UserId, n.IsRead, n.CreatedAt });

            builder.Entity<ChatMessage>()
                .HasIndex(m => new { m.ConversationId, m.CreatedAt });

            // Seed data
            SeedData(builder);
        }

        private void SeedData(ModelBuilder builder)
        {
            // Seed Career Roles
            builder.Entity<CareerRole>().HasData(
                new CareerRole { Id = 1, Title = "Software Engineer", Description = "Design, develop and maintain software applications and systems.", Icon = "fa-code", DemandLevel = "High", AverageSalary = "₹8-25 LPA" },
                new CareerRole { Id = 2, Title = "Data Analyst", Description = "Analyze data to extract insights and support business decisions.", Icon = "fa-chart-bar", DemandLevel = "High", AverageSalary = "₹6-18 LPA" },
                new CareerRole { Id = 3, Title = "Data Scientist", Description = "Build ML models and derive insights from complex datasets.", Icon = "fa-brain", DemandLevel = "High", AverageSalary = "₹10-30 LPA" },
                new CareerRole { Id = 4, Title = "Cloud Engineer", Description = "Design and manage cloud infrastructure on AWS, Azure, GCP.", Icon = "fa-cloud", DemandLevel = "High", AverageSalary = "₹10-28 LPA" },
                new CareerRole { Id = 5, Title = "DevOps Engineer", Description = "Bridge development and operations using CI/CD and automation.", Icon = "fa-infinity", DemandLevel = "High", AverageSalary = "₹8-22 LPA" },
                new CareerRole { Id = 6, Title = "Cybersecurity Analyst", Description = "Protect systems and networks from cyber threats.", Icon = "fa-shield-halved", DemandLevel = "High", AverageSalary = "₹8-24 LPA" },
                new CareerRole { Id = 7, Title = "UI/UX Designer", Description = "Design intuitive and engaging user interfaces.", Icon = "fa-palette", DemandLevel = "Medium", AverageSalary = "₹5-16 LPA" },
                new CareerRole { Id = 8, Title = "Full Stack Developer", Description = "Build complete web applications from front-end to back-end.", Icon = "fa-layer-group", DemandLevel = "High", AverageSalary = "₹7-20 LPA" }
            );

            // Seed Skills
            builder.Entity<Skill>().HasData(
                // Technical
                new Skill { Id = 1, Name = "C#", Category = "Technical", Description = "C# programming language", Icon = "fa-code" },
                new Skill { Id = 2, Name = "Java", Category = "Technical", Description = "Java programming language", Icon = "fa-java" },
                new Skill { Id = 3, Name = "Python", Category = "Technical", Description = "Python programming language", Icon = "fa-python" },
                new Skill { Id = 4, Name = "JavaScript", Category = "Technical", Description = "JavaScript programming language", Icon = "fa-js" },
                new Skill { Id = 5, Name = "SQL", Category = "Technical", Description = "Structured Query Language for databases", Icon = "fa-database" },
                new Skill { Id = 6, Name = "ASP.NET Core", Category = "Technical", Description = "Microsoft ASP.NET Core web framework", Icon = "fa-server" },
                new Skill { Id = 7, Name = "React", Category = "Technical", Description = "React JavaScript library for UI", Icon = "fa-react" },
                new Skill { Id = 8, Name = "Data Structures & Algorithms", Category = "Technical", Description = "DSA fundamentals", Icon = "fa-diagram-project" },
                new Skill { Id = 9, Name = "REST APIs", Category = "Technical", Description = "RESTful API design and development", Icon = "fa-plug" },
                new Skill { Id = 10, Name = "Git & Version Control", Category = "Technical", Description = "Git, GitHub version control", Icon = "fa-code-branch" },
                new Skill { Id = 11, Name = "System Design", Category = "Technical", Description = "Scalable system architecture design", Icon = "fa-sitemap" },
                new Skill { Id = 12, Name = "OOP", Category = "Technical", Description = "Object-Oriented Programming principles", Icon = "fa-cubes" },
                new Skill { Id = 13, Name = "Machine Learning", Category = "Technical", Description = "ML algorithms and model building", Icon = "fa-robot" },
                new Skill { Id = 14, Name = "Cloud (AWS/Azure)", Category = "Technical", Description = "Cloud platforms and services", Icon = "fa-cloud" },
                new Skill { Id = 15, Name = "Docker & Kubernetes", Category = "Technical", Description = "Containerization and orchestration", Icon = "fa-box" },
                new Skill { Id = 16, Name = "Statistics & Math", Category = "Technical", Description = "Statistical analysis and mathematics", Icon = "fa-square-root-variable" },
                new Skill { Id = 17, Name = "Cybersecurity Fundamentals", Category = "Technical", Description = "Network security, threats, defense", Icon = "fa-shield-halved" },
                new Skill { Id = 18, Name = "UI/UX Design", Category = "Technical", Description = "User interface and experience design", Icon = "fa-pen-ruler" },
                // Aptitude
                new Skill { Id = 19, Name = "Logical Reasoning", Category = "Aptitude", Description = "Logical and analytical thinking", Icon = "fa-lightbulb" },
                new Skill { Id = 20, Name = "Problem Solving", Category = "Aptitude", Description = "Structured problem-solving skills", Icon = "fa-puzzle-piece" },
                // Behavioral
                new Skill { Id = 21, Name = "Communication", Category = "Behavioral", Description = "Verbal and written communication", Icon = "fa-comments" },
                new Skill { Id = 22, Name = "Teamwork", Category = "Behavioral", Description = "Collaboration and teamwork", Icon = "fa-people-group" }
            );

            // Seed Career Skill Requirements for Software Engineer (Role 1)
            builder.Entity<CareerSkillRequirement>().HasData(
                new CareerSkillRequirement { Id = 1, CareerRoleId = 1, SkillId = 1, RequiredLevel = 80, Priority = "High" },  // C#
                new CareerSkillRequirement { Id = 2, CareerRoleId = 1, SkillId = 5, RequiredLevel = 75, Priority = "High" },  // SQL
                new CareerSkillRequirement { Id = 3, CareerRoleId = 1, SkillId = 6, RequiredLevel = 75, Priority = "High" },  // ASP.NET Core
                new CareerSkillRequirement { Id = 4, CareerRoleId = 1, SkillId = 8, RequiredLevel = 80, Priority = "High" },  // DSA
                new CareerSkillRequirement { Id = 5, CareerRoleId = 1, SkillId = 9, RequiredLevel = 70, Priority = "High" },  // REST APIs
                new CareerSkillRequirement { Id = 6, CareerRoleId = 1, SkillId = 10, RequiredLevel = 65, Priority = "Medium" }, // Git
                new CareerSkillRequirement { Id = 7, CareerRoleId = 1, SkillId = 11, RequiredLevel = 70, Priority = "High" },  // System Design
                new CareerSkillRequirement { Id = 8, CareerRoleId = 1, SkillId = 12, RequiredLevel = 80, Priority = "High" },  // OOP

                // Data Analyst (Role 2)
                new CareerSkillRequirement { Id = 9, CareerRoleId = 2, SkillId = 3, RequiredLevel = 75, Priority = "High" },   // Python
                new CareerSkillRequirement { Id = 10, CareerRoleId = 2, SkillId = 5, RequiredLevel = 85, Priority = "High" },  // SQL
                new CareerSkillRequirement { Id = 11, CareerRoleId = 2, SkillId = 16, RequiredLevel = 75, Priority = "High" }, // Statistics
                new CareerSkillRequirement { Id = 12, CareerRoleId = 2, SkillId = 19, RequiredLevel = 70, Priority = "Medium" }, // Logical Reasoning
                new CareerSkillRequirement { Id = 13, CareerRoleId = 2, SkillId = 21, RequiredLevel = 70, Priority = "Medium" }, // Communication

                // Data Scientist (Role 3)
                new CareerSkillRequirement { Id = 14, CareerRoleId = 3, SkillId = 3, RequiredLevel = 85, Priority = "High" },  // Python
                new CareerSkillRequirement { Id = 15, CareerRoleId = 3, SkillId = 13, RequiredLevel = 80, Priority = "High" }, // ML
                new CareerSkillRequirement { Id = 16, CareerRoleId = 3, SkillId = 16, RequiredLevel = 85, Priority = "High" }, // Statistics
                new CareerSkillRequirement { Id = 17, CareerRoleId = 3, SkillId = 5, RequiredLevel = 70, Priority = "Medium" }, // SQL

                // Cloud Engineer (Role 4)
                new CareerSkillRequirement { Id = 18, CareerRoleId = 4, SkillId = 14, RequiredLevel = 85, Priority = "High" }, // Cloud
                new CareerSkillRequirement { Id = 19, CareerRoleId = 4, SkillId = 15, RequiredLevel = 75, Priority = "High" }, // Docker/K8s
                new CareerSkillRequirement { Id = 20, CareerRoleId = 4, SkillId = 9, RequiredLevel = 65, Priority = "Medium" }, // REST APIs
                new CareerSkillRequirement { Id = 21, CareerRoleId = 4, SkillId = 10, RequiredLevel = 70, Priority = "High" }, // Git

                // Cybersecurity (Role 6)
                new CareerSkillRequirement { Id = 22, CareerRoleId = 6, SkillId = 17, RequiredLevel = 85, Priority = "High" }, // Cybersec
                new CareerSkillRequirement { Id = 23, CareerRoleId = 6, SkillId = 14, RequiredLevel = 65, Priority = "Medium" }, // Cloud
                new CareerSkillRequirement { Id = 24, CareerRoleId = 6, SkillId = 9, RequiredLevel = 70, Priority = "High" }, // REST APIs

                // UI/UX (Role 7)
                new CareerSkillRequirement { Id = 25, CareerRoleId = 7, SkillId = 18, RequiredLevel = 85, Priority = "High" }, // UI/UX
                new CareerSkillRequirement { Id = 26, CareerRoleId = 7, SkillId = 4, RequiredLevel = 65, Priority = "Medium" }, // JavaScript
                new CareerSkillRequirement { Id = 27, CareerRoleId = 7, SkillId = 21, RequiredLevel = 75, Priority = "High" }, // Communication

                // Full Stack (Role 8)
                new CareerSkillRequirement { Id = 28, CareerRoleId = 8, SkillId = 4, RequiredLevel = 80, Priority = "High" },  // JavaScript
                new CareerSkillRequirement { Id = 29, CareerRoleId = 8, SkillId = 7, RequiredLevel = 75, Priority = "High" },  // React
                new CareerSkillRequirement { Id = 30, CareerRoleId = 8, SkillId = 5, RequiredLevel = 70, Priority = "High" },  // SQL
                new CareerSkillRequirement { Id = 31, CareerRoleId = 8, SkillId = 9, RequiredLevel = 75, Priority = "High" },  // REST APIs
                new CareerSkillRequirement { Id = 32, CareerRoleId = 8, SkillId = 10, RequiredLevel = 65, Priority = "Medium" } // Git
            );

            // Seed Assessments
            builder.Entity<Assessment>().HasData(
                new Assessment { Id = 1, Title = "C# Fundamentals Assessment", Description = "Test your knowledge of C# programming basics, OOP, and advanced concepts.", CareerRoleId = 1, Category = "Technical", Difficulty = "Intermediate", DurationMinutes = 20 },
                new Assessment { Id = 2, Title = "SQL & Database Assessment", Description = "Test your SQL query skills, normalization, and database design.", CareerRoleId = 1, Category = "Technical", Difficulty = "Intermediate", DurationMinutes = 20 },
                new Assessment { Id = 3, Title = "Data Structures & Algorithms", Description = "Test your DSA knowledge including arrays, trees, sorting, and complexity.", CareerRoleId = 1, Category = "Technical", Difficulty = "Advanced", DurationMinutes = 30 },
                new Assessment { Id = 4, Title = "ASP.NET Core & REST APIs", Description = "Test your knowledge of ASP.NET Core MVC, Web API, and REST principles.", CareerRoleId = 1, Category = "Technical", Difficulty = "Intermediate", DurationMinutes = 20 },
                new Assessment { Id = 5, Title = "Python & Data Analysis", Description = "Test your Python skills for data analysis using pandas, numpy.", CareerRoleId = 2, Category = "Technical", Difficulty = "Intermediate", DurationMinutes = 20 },
                new Assessment { Id = 6, Title = "Logical Reasoning & Aptitude", Description = "Test your logical reasoning, problem-solving, and quantitative aptitude.", Category = "Aptitude", Difficulty = "Intermediate", DurationMinutes = 20 }
            );

            // Seed Questions for Assessment 1 (C# Fundamentals)
            builder.Entity<Question>().HasData(
                new Question { Id = 1, AssessmentId = 1, SkillId = 12, QuestionText = "Which SOLID principle states that a class should have only one reason to change?", Difficulty = "Medium", Points = 1, OrderIndex = 1 },
                new Question { Id = 2, AssessmentId = 1, SkillId = 1, QuestionText = "What is the difference between 'ref' and 'out' parameters in C#?", Difficulty = "Medium", Points = 1, OrderIndex = 2 },
                new Question { Id = 3, AssessmentId = 1, SkillId = 12, QuestionText = "Which of the following is NOT a pillar of Object-Oriented Programming?", Difficulty = "Easy", Points = 1, OrderIndex = 3 },
                new Question { Id = 4, AssessmentId = 1, SkillId = 1, QuestionText = "What does the 'sealed' keyword do in C#?", Difficulty = "Medium", Points = 1, OrderIndex = 4 },
                new Question { Id = 5, AssessmentId = 1, SkillId = 1, QuestionText = "What is a delegate in C#?", Difficulty = "Medium", Points = 1, OrderIndex = 5 },
                new Question { Id = 6, AssessmentId = 1, SkillId = 1, QuestionText = "Which collection type in C# allows key-value pairs with fast lookup?", Difficulty = "Easy", Points = 1, OrderIndex = 6 },
                new Question { Id = 7, AssessmentId = 1, SkillId = 12, QuestionText = "What is polymorphism in OOP?", Difficulty = "Easy", Points = 1, OrderIndex = 7 },
                new Question { Id = 8, AssessmentId = 1, SkillId = 1, QuestionText = "What keyword is used to implement asynchronous programming in C#?", Difficulty = "Medium", Points = 1, OrderIndex = 8 },
                new Question { Id = 9, AssessmentId = 1, SkillId = 1, QuestionText = "What is the purpose of the 'using' statement in C#?", Difficulty = "Easy", Points = 1, OrderIndex = 9 },
                new Question { Id = 10, AssessmentId = 1, SkillId = 12, QuestionText = "What is the Liskov Substitution Principle?", Difficulty = "Hard", Points = 1, OrderIndex = 10 }
            );

            // Seed Options for Question 1
            builder.Entity<QuestionOption>().HasData(
                new QuestionOption { Id = 1, QuestionId = 1, OptionText = "Open/Closed Principle", IsCorrect = false, OrderIndex = 1 },
                new QuestionOption { Id = 2, QuestionId = 1, OptionText = "Single Responsibility Principle", IsCorrect = true, OrderIndex = 2 },
                new QuestionOption { Id = 3, QuestionId = 1, OptionText = "Liskov Substitution Principle", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 4, QuestionId = 1, OptionText = "Dependency Inversion Principle", IsCorrect = false, OrderIndex = 4 },
                // Q2
                new QuestionOption { Id = 5, QuestionId = 2, OptionText = "'ref' requires initialization before passing; 'out' does not", IsCorrect = true, OrderIndex = 1 },
                new QuestionOption { Id = 6, QuestionId = 2, OptionText = "'out' requires initialization before passing; 'ref' does not", IsCorrect = false, OrderIndex = 2 },
                new QuestionOption { Id = 7, QuestionId = 2, OptionText = "Both are identical in behavior", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 8, QuestionId = 2, OptionText = "Neither require initialization", IsCorrect = false, OrderIndex = 4 },
                // Q3
                new QuestionOption { Id = 9, QuestionId = 3, OptionText = "Encapsulation", IsCorrect = false, OrderIndex = 1 },
                new QuestionOption { Id = 10, QuestionId = 3, OptionText = "Polymorphism", IsCorrect = false, OrderIndex = 2 },
                new QuestionOption { Id = 11, QuestionId = 3, OptionText = "Compilation", IsCorrect = true, OrderIndex = 3 },
                new QuestionOption { Id = 12, QuestionId = 3, OptionText = "Inheritance", IsCorrect = false, OrderIndex = 4 },
                // Q4
                new QuestionOption { Id = 13, QuestionId = 4, OptionText = "Prevents a class from being instantiated", IsCorrect = false, OrderIndex = 1 },
                new QuestionOption { Id = 14, QuestionId = 4, OptionText = "Prevents a class from being inherited", IsCorrect = true, OrderIndex = 2 },
                new QuestionOption { Id = 15, QuestionId = 4, OptionText = "Makes all members readonly", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 16, QuestionId = 4, OptionText = "Marks the class as abstract", IsCorrect = false, OrderIndex = 4 },
                // Q5
                new QuestionOption { Id = 17, QuestionId = 5, OptionText = "A type that represents a reference to a method", IsCorrect = true, OrderIndex = 1 },
                new QuestionOption { Id = 18, QuestionId = 5, OptionText = "A class that cannot be inherited", IsCorrect = false, OrderIndex = 2 },
                new QuestionOption { Id = 19, QuestionId = 5, OptionText = "An interface with a single method", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 20, QuestionId = 5, OptionText = "A special kind of property", IsCorrect = false, OrderIndex = 4 },
                // Q6
                new QuestionOption { Id = 21, QuestionId = 6, OptionText = "List<T>", IsCorrect = false, OrderIndex = 1 },
                new QuestionOption { Id = 22, QuestionId = 6, OptionText = "Dictionary<TKey, TValue>", IsCorrect = true, OrderIndex = 2 },
                new QuestionOption { Id = 23, QuestionId = 6, OptionText = "Queue<T>", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 24, QuestionId = 6, OptionText = "Stack<T>", IsCorrect = false, OrderIndex = 4 },
                // Q7
                new QuestionOption { Id = 25, QuestionId = 7, OptionText = "The ability of a class to have multiple constructors", IsCorrect = false, OrderIndex = 1 },
                new QuestionOption { Id = 26, QuestionId = 7, OptionText = "The ability of different objects to respond to the same interface in different ways", IsCorrect = true, OrderIndex = 2 },
                new QuestionOption { Id = 27, QuestionId = 7, OptionText = "The ability to hide internal data", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 28, QuestionId = 7, OptionText = "Inheriting properties from a base class", IsCorrect = false, OrderIndex = 4 },
                // Q8
                new QuestionOption { Id = 29, QuestionId = 8, OptionText = "async/await", IsCorrect = true, OrderIndex = 1 },
                new QuestionOption { Id = 30, QuestionId = 8, OptionText = "parallel/sync", IsCorrect = false, OrderIndex = 2 },
                new QuestionOption { Id = 31, QuestionId = 8, OptionText = "thread/lock", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 32, QuestionId = 8, OptionText = "defer/await", IsCorrect = false, OrderIndex = 4 },
                // Q9
                new QuestionOption { Id = 33, QuestionId = 9, OptionText = "To import namespaces", IsCorrect = false, OrderIndex = 1 },
                new QuestionOption { Id = 34, QuestionId = 9, OptionText = "To ensure Dispose() is called on an object when it goes out of scope", IsCorrect = true, OrderIndex = 2 },
                new QuestionOption { Id = 35, QuestionId = 9, OptionText = "To declare a variable in a specific scope", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 36, QuestionId = 9, OptionText = "To handle exceptions", IsCorrect = false, OrderIndex = 4 },
                // Q10
                new QuestionOption { Id = 37, QuestionId = 10, OptionText = "Subtypes must be substitutable for their base types without altering correctness", IsCorrect = true, OrderIndex = 1 },
                new QuestionOption { Id = 38, QuestionId = 10, OptionText = "A class should depend on abstractions, not concretions", IsCorrect = false, OrderIndex = 2 },
                new QuestionOption { Id = 39, QuestionId = 10, OptionText = "Software entities should be open for extension but closed for modification", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 40, QuestionId = 10, OptionText = "A class should have a single reason to change", IsCorrect = false, OrderIndex = 4 }
            );

            // Seed SQL Assessment Questions (Assessment 2 - 10 Full Questions)
            builder.Entity<Question>().HasData(
                new Question { Id = 11, AssessmentId = 2, SkillId = 5, QuestionText = "Which SQL clause is used to filter results after grouping?", Difficulty = "Medium", Points = 1, OrderIndex = 1 },
                new Question { Id = 12, AssessmentId = 2, SkillId = 5, QuestionText = "What is the difference between INNER JOIN and LEFT JOIN?", Difficulty = "Medium", Points = 1, OrderIndex = 2 },
                new Question { Id = 13, AssessmentId = 2, SkillId = 5, QuestionText = "Which normal form eliminates transitive dependencies?", Difficulty = "Hard", Points = 1, OrderIndex = 3 },
                new Question { Id = 14, AssessmentId = 2, SkillId = 5, QuestionText = "What does the DISTINCT keyword do in SQL?", Difficulty = "Easy", Points = 1, OrderIndex = 4 },
                new Question { Id = 15, AssessmentId = 2, SkillId = 5, QuestionText = "Which aggregate function returns the number of rows?", Difficulty = "Easy", Points = 1, OrderIndex = 5 },
                new Question { Id = 16, AssessmentId = 2, SkillId = 5, QuestionText = "What is the primary purpose of an index in a relational database?", Difficulty = "Medium", Points = 1, OrderIndex = 6 },
                new Question { Id = 17, AssessmentId = 2, SkillId = 5, QuestionText = "Which SQL constraint uniquely identifies each record in a table?", Difficulty = "Easy", Points = 1, OrderIndex = 7 },
                new Question { Id = 18, AssessmentId = 2, SkillId = 5, QuestionText = "What is the difference between TRUNCATE and DELETE statements in SQL?", Difficulty = "Medium", Points = 1, OrderIndex = 8 },
                new Question { Id = 19, AssessmentId = 2, SkillId = 5, QuestionText = "Which statement is used to combine the result-set of two or more SELECT queries without duplicates?", Difficulty = "Medium", Points = 1, OrderIndex = 9 },
                new Question { Id = 20, AssessmentId = 2, SkillId = 5, QuestionText = "What is an ACID transaction property ensuring transactions are either all completed or all rolled back?", Difficulty = "Hard", Points = 1, OrderIndex = 10 }
            );

            builder.Entity<QuestionOption>().HasData(
                // Q11
                new QuestionOption { Id = 41, QuestionId = 11, OptionText = "WHERE", IsCorrect = false, OrderIndex = 1 },
                new QuestionOption { Id = 42, QuestionId = 11, OptionText = "HAVING", IsCorrect = true, OrderIndex = 2 },
                new QuestionOption { Id = 43, QuestionId = 11, OptionText = "GROUP BY", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 44, QuestionId = 11, OptionText = "FILTER", IsCorrect = false, OrderIndex = 4 },
                // Q12
                new QuestionOption { Id = 45, QuestionId = 12, OptionText = "INNER JOIN returns only matching rows; LEFT JOIN returns all rows from the left table plus matches", IsCorrect = true, OrderIndex = 1 },
                new QuestionOption { Id = 46, QuestionId = 12, OptionText = "LEFT JOIN returns only matching rows; INNER JOIN returns all rows", IsCorrect = false, OrderIndex = 2 },
                new QuestionOption { Id = 47, QuestionId = 12, OptionText = "Both return the same result", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 48, QuestionId = 12, OptionText = "INNER JOIN is slower than LEFT JOIN", IsCorrect = false, OrderIndex = 4 },
                // Q13
                new QuestionOption { Id = 49, QuestionId = 13, OptionText = "1NF", IsCorrect = false, OrderIndex = 1 },
                new QuestionOption { Id = 50, QuestionId = 13, OptionText = "2NF", IsCorrect = false, OrderIndex = 2 },
                new QuestionOption { Id = 51, QuestionId = 13, OptionText = "3NF", IsCorrect = true, OrderIndex = 3 },
                new QuestionOption { Id = 52, QuestionId = 13, OptionText = "BCNF", IsCorrect = false, OrderIndex = 4 },
                // Q14
                new QuestionOption { Id = 53, QuestionId = 14, OptionText = "Removes duplicate rows from results", IsCorrect = true, OrderIndex = 1 },
                new QuestionOption { Id = 54, QuestionId = 14, OptionText = "Selects only unique tables", IsCorrect = false, OrderIndex = 2 },
                new QuestionOption { Id = 55, QuestionId = 14, OptionText = "Creates a new unique index", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 56, QuestionId = 14, OptionText = "Filters NULL values", IsCorrect = false, OrderIndex = 4 },
                // Q15
                new QuestionOption { Id = 57, QuestionId = 15, OptionText = "SUM()", IsCorrect = false, OrderIndex = 1 },
                new QuestionOption { Id = 58, QuestionId = 15, OptionText = "COUNT()", IsCorrect = true, OrderIndex = 2 },
                new QuestionOption { Id = 59, QuestionId = 15, OptionText = "MAX()", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 60, QuestionId = 15, OptionText = "AVG()", IsCorrect = false, OrderIndex = 4 },
                // Q16
                new QuestionOption { Id = 61, QuestionId = 16, OptionText = "Speed up data retrieval queries", IsCorrect = true, OrderIndex = 1 },
                new QuestionOption { Id = 62, QuestionId = 16, OptionText = "Encrypt sensitive table columns", IsCorrect = false, OrderIndex = 2 },
                new QuestionOption { Id = 63, QuestionId = 16, OptionText = "Enforce foreign key constraints", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 64, QuestionId = 16, OptionText = "Compress storage size on disk", IsCorrect = false, OrderIndex = 4 },
                // Q17
                new QuestionOption { Id = 65, QuestionId = 17, OptionText = "PRIMARY KEY", IsCorrect = true, OrderIndex = 1 },
                new QuestionOption { Id = 66, QuestionId = 17, OptionText = "FOREIGN KEY", IsCorrect = false, OrderIndex = 2 },
                new QuestionOption { Id = 67, QuestionId = 17, OptionText = "CHECK", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 68, QuestionId = 17, OptionText = "DEFAULT", IsCorrect = false, OrderIndex = 4 },
                // Q18
                new QuestionOption { Id = 69, QuestionId = 18, OptionText = "TRUNCATE is a DDL operation that resets identity and is faster; DELETE is DML and logs per row", IsCorrect = true, OrderIndex = 1 },
                new QuestionOption { Id = 70, QuestionId = 18, OptionText = "DELETE cannot have a WHERE clause", IsCorrect = false, OrderIndex = 2 },
                new QuestionOption { Id = 71, QuestionId = 18, OptionText = "TRUNCATE only deletes columns", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 72, QuestionId = 18, OptionText = "There is no difference", IsCorrect = false, OrderIndex = 4 },
                // Q19
                new QuestionOption { Id = 73, QuestionId = 19, OptionText = "UNION", IsCorrect = true, OrderIndex = 1 },
                new QuestionOption { Id = 74, QuestionId = 19, OptionText = "UNION ALL", IsCorrect = false, OrderIndex = 2 },
                new QuestionOption { Id = 75, QuestionId = 19, OptionText = "JOIN", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 76, QuestionId = 19, OptionText = "MERGE", IsCorrect = false, OrderIndex = 4 },
                // Q20
                new QuestionOption { Id = 77, QuestionId = 20, OptionText = "Atomicity", IsCorrect = true, OrderIndex = 1 },
                new QuestionOption { Id = 78, QuestionId = 20, OptionText = "Consistency", IsCorrect = false, OrderIndex = 2 },
                new QuestionOption { Id = 79, QuestionId = 20, OptionText = "Isolation", IsCorrect = false, OrderIndex = 3 },
                new QuestionOption { Id = 80, QuestionId = 20, OptionText = "Durability", IsCorrect = false, OrderIndex = 4 }
            );

            // Seed Learning Resources (Featuring Coursera, NPTEL/IIT, and Modern Web)
            builder.Entity<LearningResource>().HasData(
                new LearningResource { Id = 1, Title = "C# Fundamentals for Beginners", Description = "Complete beginner course covering C# basics, OOP, and collections.", Url = "https://learn.microsoft.com/dotnet/csharp/", ResourceType = "Course", Difficulty = "Beginner", EstimatedHours = 8, Provider = "Microsoft Learn", IsFree = true },
                new LearningResource { Id = 2, Title = "ASP.NET Core Web API Tutorial", Description = "Build RESTful APIs with ASP.NET Core from scratch.", Url = "https://learn.microsoft.com/aspnet/core/", ResourceType = "Course", Difficulty = "Intermediate", EstimatedHours = 6, Provider = "Microsoft Learn", IsFree = true },
                new LearningResource { Id = 3, Title = "Data Structures & Algorithms in C#", Description = "Complete DSA course with problem-solving practice.", Url = "https://www.freecodecamp.org/", ResourceType = "Course", Difficulty = "Advanced", EstimatedHours = 20, Provider = "freeCodeCamp", IsFree = true },
                new LearningResource { Id = 4, Title = "SQL for Data Analysis", Description = "Master SQL queries, joins, aggregations, and window functions.", Url = "https://mode.com/sql-tutorial/", ResourceType = "Course", Difficulty = "Intermediate", EstimatedHours = 5, Provider = "Mode Analytics", IsFree = true },
                new LearningResource { Id = 5, Title = "System Design Primer", Description = "Learn large-scale system design concepts used in interviews.", Url = "https://github.com/donnemartin/system-design-primer", ResourceType = "Documentation", Difficulty = "Advanced", EstimatedHours = 15, Provider = "GitHub", IsFree = true },
                new LearningResource { Id = 6, Title = "Python for Data Science", Description = "Python programming for data analysis with pandas and matplotlib.", Url = "https://www.freecodecamp.org/learn/scientific-computing-with-python/", ResourceType = "Course", Difficulty = "Beginner", EstimatedHours = 7, Provider = "freeCodeCamp", IsFree = true },
                new LearningResource { Id = 7, Title = "Machine Learning Crash Course", Description = "Google's fast-paced introduction to ML concepts.", Url = "https://developers.google.com/machine-learning/crash-course", ResourceType = "Course", Difficulty = "Intermediate", EstimatedHours = 15, Provider = "Google", IsFree = true },
                new LearningResource { Id = 8, Title = "Git & GitHub for Beginners", Description = "Version control fundamentals with Git and GitHub.", Url = "https://www.youtube.com/watch?v=RGOj5yH7evk", ResourceType = "Video", Difficulty = "Beginner", EstimatedHours = 3, Provider = "freeCodeCamp YouTube", IsFree = true },
                new LearningResource { Id = 9, Title = "AWS Cloud Practitioner Essentials", Description = "Introduction to AWS cloud services and architecture.", Url = "https://explore.skillbuilder.aws/learn", ResourceType = "Course", Difficulty = "Beginner", EstimatedHours = 10, Provider = "AWS", IsFree = true },
                new LearningResource { Id = 10, Title = "OOP Design Patterns in C#", Description = "Learn classic design patterns with C# examples.", Url = "https://refactoring.guru/design-patterns/csharp", ResourceType = "Article", Difficulty = "Advanced", EstimatedHours = 8, Provider = "Refactoring.Guru", IsFree = true },
                // ── Coursera Certifications ──
                new LearningResource { Id = 11, Title = "Meta Back-End Developer Certificate", Description = "Industry-standard professional certificate by Meta covering Python, SQL, RESTful APIs, Git, and Linux.", Url = "https://www.coursera.org/professional-certificates/meta-back-end-developer", ResourceType = "Course", Difficulty = "Intermediate", EstimatedHours = 35, Provider = "Meta / Coursera", IsFree = false },
                new LearningResource { Id = 12, Title = "Data Structures and Algorithms Specialization", Description = "Rigorous algorithmic training and problem solving by UC San Diego on Coursera.", Url = "https://www.coursera.org/specializations/data-structures-algorithms", ResourceType = "Course", Difficulty = "Advanced", EstimatedHours = 40, Provider = "UC San Diego / Coursera", IsFree = false },
                new LearningResource { Id = 13, Title = "Full Stack Web Development with React", Description = "Modern React hooks, component architecture, state management, and interactive UIs.", Url = "https://react.dev/learn", ResourceType = "Course", Difficulty = "Intermediate", EstimatedHours = 25, Provider = "React Official", IsFree = true },
                new LearningResource { Id = 14, Title = "Google Cloud Engineering Certificate", Description = "Deploy applications, monitor operations, and manage cloud solutions on GCP.", Url = "https://cloud.google.com/learn/training", ResourceType = "Course", Difficulty = "Intermediate", EstimatedHours = 28, Provider = "Google Cloud", IsFree = true },
                // ── NPTEL / SWAYAM (IITs) ──
                new LearningResource { Id = 15, Title = "Programming, Data Structures & Algorithms", Description = "Official NPTEL certification by Prof. Madhavan Mukund (IIT Madras) on data structures and complexity.", Url = "https://nptel.ac.in/courses/106106145", ResourceType = "Course", Difficulty = "Intermediate", EstimatedHours = 30, Provider = "IIT Madras / NPTEL", IsFree = true },
                new LearningResource { Id = 16, Title = "Database Management System (DBMS)", Description = "Premier NPTEL curriculum by Prof. Partha Pratim Das (IIT Kharagpur) on SQL, relational design, and indexing.", Url = "https://nptel.ac.in/courses/106105175", ResourceType = "Course", Difficulty = "Intermediate", EstimatedHours = 30, Provider = "IIT Kharagpur / NPTEL", IsFree = true },
                new LearningResource { Id = 17, Title = "Object Oriented System Development & Design Patterns", Description = "NPTEL university program on OOP, Gang-of-Four design patterns, and enterprise software architecture.", Url = "https://nptel.ac.in/courses/106105224", ResourceType = "Course", Difficulty = "Advanced", EstimatedHours = 25, Provider = "IIT Kharagpur / NPTEL", IsFree = true },
                // ── Modern Web ──
                new LearningResource { Id = 18, Title = "Full Stack Open: Deep Dive Into Modern Web", Description = "World-renowned modern web curriculum covering React, Redux, Node.js, REST APIs, TypeScript, and CI/CD.", Url = "https://fullstackopen.com/en/", ResourceType = "Course", Difficulty = "Intermediate", EstimatedHours = 35, Provider = "University of Helsinki", IsFree = true }
            );

            // Seed Resource-Skill Mappings
            builder.Entity<ResourceSkillMapping>().HasData(
                new ResourceSkillMapping { Id = 1, LearningResourceId = 1, SkillId = 1 },   // C# course -> C#
                new ResourceSkillMapping { Id = 2, LearningResourceId = 1, SkillId = 12 },  // C# course -> OOP
                new ResourceSkillMapping { Id = 3, LearningResourceId = 2, SkillId = 6 },   // ASP.NET course -> ASP.NET
                new ResourceSkillMapping { Id = 4, LearningResourceId = 2, SkillId = 9 },   // ASP.NET course -> REST APIs
                new ResourceSkillMapping { Id = 5, LearningResourceId = 3, SkillId = 8 },   // DSA course -> DSA
                new ResourceSkillMapping { Id = 6, LearningResourceId = 4, SkillId = 5 },   // SQL course -> SQL
                new ResourceSkillMapping { Id = 7, LearningResourceId = 5, SkillId = 11 },  // System Design -> System Design
                new ResourceSkillMapping { Id = 8, LearningResourceId = 6, SkillId = 3 },   // Python -> Python
                new ResourceSkillMapping { Id = 9, LearningResourceId = 7, SkillId = 13 },  // ML course -> ML
                new ResourceSkillMapping { Id = 10, LearningResourceId = 8, SkillId = 10 }, // Git -> Git
                new ResourceSkillMapping { Id = 11, LearningResourceId = 9, SkillId = 14 }, // AWS -> Cloud
                new ResourceSkillMapping { Id = 12, LearningResourceId = 10, SkillId = 12 }, // Patterns -> OOP
                // Coursera mappings
                new ResourceSkillMapping { Id = 13, LearningResourceId = 11, SkillId = 9 },  // Meta -> REST APIs
                new ResourceSkillMapping { Id = 14, LearningResourceId = 11, SkillId = 5 },  // Meta -> SQL
                new ResourceSkillMapping { Id = 15, LearningResourceId = 11, SkillId = 10 }, // Meta -> Git
                new ResourceSkillMapping { Id = 16, LearningResourceId = 12, SkillId = 8 },  // UCSD -> DSA
                new ResourceSkillMapping { Id = 17, LearningResourceId = 12, SkillId = 20 }, // UCSD -> Problem Solving
                new ResourceSkillMapping { Id = 18, LearningResourceId = 13, SkillId = 7 },  // HKUST -> React
                new ResourceSkillMapping { Id = 19, LearningResourceId = 13, SkillId = 4 },  // HKUST -> JS
                new ResourceSkillMapping { Id = 20, LearningResourceId = 14, SkillId = 14 }, // Google Cloud -> Cloud
                // NPTEL mappings
                new ResourceSkillMapping { Id = 21, LearningResourceId = 15, SkillId = 8 },  // IIT Madras -> DSA
                new ResourceSkillMapping { Id = 22, LearningResourceId = 15, SkillId = 3 },  // IIT Madras -> Python
                new ResourceSkillMapping { Id = 23, LearningResourceId = 16, SkillId = 5 },  // IIT Kharagpur -> SQL
                new ResourceSkillMapping { Id = 24, LearningResourceId = 17, SkillId = 12 }, // IIT Kharagpur -> OOP
                new ResourceSkillMapping { Id = 25, LearningResourceId = 17, SkillId = 11 }, // IIT Kharagpur -> System Design
                // Modern Web
                new ResourceSkillMapping { Id = 26, LearningResourceId = 18, SkillId = 7 },  // Helsinki -> React
                new ResourceSkillMapping { Id = 27, LearningResourceId = 18, SkillId = 9 },  // Helsinki -> REST APIs
                new ResourceSkillMapping { Id = 28, LearningResourceId = 18, SkillId = 4 }   // Helsinki -> JavaScript
            );
        }
    }
}
