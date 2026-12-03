using CareerAI.Data;
using CareerAI.Models;
using CareerAI.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ─── Services ───────────────────────────────────────────────────────────────
builder.Services.AddControllersWithViews();
builder.Services.AddControllers(); // for API
builder.Services.AddSignalR();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// EF Core + SQL Server
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite("Data Source=careerai.db"));

// ASP.NET Core Identity
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequiredLength = 6;
    options.Password.RequireLowercase = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
    options.SignIn.RequireConfirmedAccount = false;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

// Auth cookie settings
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromDays(7);
});

// Custom Services
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<SkillGapService>();
builder.Services.AddScoped<AssessmentService>();
builder.Services.AddScoped<RecommendationService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<WorkPlanService>();

// Backend Micro-Engines
builder.Services.AddSingleton<CareerAI.Backend.Engines.CompetencyScoringEngine>();
builder.Services.AddSingleton<CareerAI.Backend.Engines.StudentRiskDetector>();
builder.Services.AddSingleton<CareerAI.Backend.Engines.SandboxExecutionEngine>();

// Session (for assessment state)
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(60);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

// CORS for Decoupled Frontend + SignalR Credentials
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.SetIsOriginAllowed(_ => true)
              .AllowAnyMethod()
              .AllowAnyHeader()
              .AllowCredentials();
    });
});

// Render dynamic PORT configuration
var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrEmpty(port))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

var app = builder.Build();

// ─── Middleware ──────────────────────────────────────────────────────────────
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseCors("AllowFrontend");
app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "CareerAI API v1");
    c.RoutePrefix = "swagger";
});
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

// Enforce authenticated Bearer / query token before SignalR hub negotiate or connection
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/hubs") && !HttpMethods.IsOptions(ctx.Request.Method))
    {
        var dp = ctx.RequestServices.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>();
        string? raw = ctx.Request.Query["access_token"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(raw))
        {
            var auth = ctx.Request.Headers.Authorization.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                raw = auth["Bearer ".Length..].Trim();
        }
        if (CareerAI.Hubs.HubAuthHelper.ValidateRawToken(dp, raw) == null)
        {
            ctx.Response.StatusCode = 401;
            return;
        }
    }
    await next();
});

// Health check endpoint for Render monitoring
app.MapGet("/api/health", () => Results.Ok(new
{
    status = "online",
    timestamp = DateTime.UtcNow,
    service = "CareerAI Backend",
    version = "1.0.0"
}));

// MVC Routes + SignalR Hubs
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapControllers(); // REST API routes
app.MapHub<CareerAI.Hubs.NotificationHub>("/hubs/notifications");
app.MapHub<CareerAI.Hubs.ChatHub>("/hubs/chat");

// ─── Seed admin account & roles on startup ───────────────────────────────────
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        db.Database.EnsureCreated();
        await db.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS ""PaymentTransactions"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_PaymentTransactions"" PRIMARY KEY AUTOINCREMENT,
                ""OrderId"" TEXT NOT NULL,
                ""PaymentId"" TEXT NULL,
                ""Signature"" TEXT NULL,
                ""StudentUserId"" TEXT NOT NULL,
                ""StudentName"" TEXT NOT NULL,
                ""MentorProfileId"" INTEGER NOT NULL,
                ""MentorName"" TEXT NOT NULL,
                ""MentorshipRequestId"" INTEGER NULL,
                ""SessionType"" TEXT NOT NULL,
                ""PreferredDate"" TEXT NULL,
                ""PreferredTime"" TEXT NULL,
                ""AmountInr"" INTEGER NOT NULL,
                ""Currency"" TEXT NOT NULL,
                ""Gateway"" TEXT NOT NULL,
                ""PaymentMethod"" TEXT NOT NULL,
                ""Status"" TEXT NOT NULL,
                ""CreatedAt"" TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS ""WorkPlans"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_WorkPlans"" PRIMARY KEY AUTOINCREMENT,
                ""StudentProfileId"" INTEGER NOT NULL,
                ""CareerRoleId"" INTEGER NULL,
                ""Title"" TEXT NOT NULL,
                ""TotalDays"" INTEGER NOT NULL,
                ""CurrentDay"" INTEGER NOT NULL,
                ""DailyHours"" INTEGER NOT NULL,
                ""OverallProgress"" INTEGER NOT NULL,
                ""Status"" TEXT NOT NULL,
                ""CreatedByRole"" TEXT NOT NULL,
                ""CreatedAt"" TEXT NOT NULL,
                ""UpdatedAt"" TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS ""WorkPlanDays"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_WorkPlanDays"" PRIMARY KEY AUTOINCREMENT,
                ""WorkPlanId"" INTEGER NOT NULL,
                ""DayNumber"" INTEGER NOT NULL,
                ""Title"" TEXT NOT NULL,
                ""Objective"" TEXT NULL,
                ""EstimatedMinutes"" INTEGER NOT NULL,
                ""Status"" TEXT NOT NULL,
                ""UnlockedAt"" TEXT NULL,
                ""CompletedAt"" TEXT NULL
            );
            CREATE TABLE IF NOT EXISTS ""WorkPlanTasks"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_WorkPlanTasks"" PRIMARY KEY AUTOINCREMENT,
                ""WorkPlanDayId"" INTEGER NOT NULL,
                ""OrderIndex"" INTEGER NOT NULL,
                ""Title"" TEXT NOT NULL,
                ""Description"" TEXT NULL,
                ""EstimatedMinutes"" INTEGER NOT NULL,
                ""Priority"" TEXT NOT NULL,
                ""TaskType"" TEXT NOT NULL,
                ""ResourceTitle"" TEXT NULL,
                ""ResourceUrl"" TEXT NULL,
                ""RequiresSubmission"" INTEGER NOT NULL,
                ""SubmissionUrl"" TEXT NULL,
                ""SubmissionNotes"" TEXT NULL,
                ""MentorFeedback"" TEXT NULL,
                ""Status"" TEXT NOT NULL,
                ""DueDate"" TEXT NULL,
                ""CompletedAt"" TEXT NULL
            );
            CREATE TABLE IF NOT EXISTS ""WorkPlanTemplates"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_WorkPlanTemplates"" PRIMARY KEY AUTOINCREMENT,
                ""CareerRoleId"" INTEGER NULL,
                ""Title"" TEXT NOT NULL,
                ""CareerName"" TEXT NOT NULL,
                ""DurationDays"" INTEGER NOT NULL,
                ""DailyMinutes"" INTEGER NOT NULL,
                ""Summary"" TEXT NULL,
                ""IsActive"" INTEGER NOT NULL,
                ""CreatedAt"" TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS ""MentorshipConversations"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_MentorshipConversations"" PRIMARY KEY AUTOINCREMENT,
                ""MentorshipRequestId"" INTEGER NOT NULL,
                ""StudentProfileId"" INTEGER NOT NULL,
                ""MentorProfileId"" INTEGER NOT NULL,
                ""Status"" TEXT NOT NULL,
                ""CreatedAt"" TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS ""ChatMessages"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_ChatMessages"" PRIMARY KEY AUTOINCREMENT,
                ""ConversationId"" INTEGER NOT NULL,
                ""SenderUserId"" TEXT NOT NULL,
                ""SenderRole"" TEXT NOT NULL,
                ""MessageText"" TEXT NOT NULL,
                ""MessageType"" TEXT NOT NULL,
                ""AttachmentUrl"" TEXT NULL,
                ""AttachmentName"" TEXT NULL,
                ""CreatedAt"" TEXT NOT NULL,
                ""ReadAt"" TEXT NULL
            );
            CREATE TABLE IF NOT EXISTS ""SessionProposals"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_SessionProposals"" PRIMARY KEY AUTOINCREMENT,
                ""ConversationId"" INTEGER NOT NULL,
                ""MentorSessionId"" INTEGER NULL,
                ""ProposedByUserId"" TEXT NOT NULL,
                ""ProposedDate"" TEXT NOT NULL,
                ""ProposedTime"" TEXT NOT NULL,
                ""Topic"" TEXT NOT NULL,
                ""DurationMinutes"" INTEGER NOT NULL,
                ""Status"" TEXT NOT NULL,
                ""Notes"" TEXT NULL,
                ""CreatedAt"" TEXT NOT NULL,
                ""UpdatedAt"" TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS ""MentorFeedbacks"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_MentorFeedbacks"" PRIMARY KEY AUTOINCREMENT,
                ""ConversationId"" INTEGER NOT NULL,
                ""MentorSessionId"" INTEGER NULL,
                ""StudentProfileId"" INTEGER NOT NULL,
                ""MentorProfileId"" INTEGER NOT NULL,
                ""Comments"" TEXT NOT NULL,
                ""ImprovementSuggestions"" TEXT NULL,
                ""Rating"" INTEGER NOT NULL,
                ""CreatedAt"" TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS ""Announcements"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_Announcements"" PRIMARY KEY AUTOINCREMENT,
                ""Title"" TEXT NOT NULL,
                ""Audience"" TEXT NOT NULL,
                ""Body"" TEXT NOT NULL,
                ""CreatedByUserId"" TEXT NULL,
                ""IsActive"" INTEGER NOT NULL,
                ""CreatedAt"" TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ""IX_ChatMessages_ConversationId_CreatedAt"" ON ""ChatMessages"" (""ConversationId"", ""CreatedAt"");
            CREATE INDEX IF NOT EXISTS ""IX_Notifications_UserId_IsRead_CreatedAt"" ON ""Notifications"" (""UserId"", ""IsRead"", ""CreatedAt"");");

        static async Task EnsureSqliteColumnAsync(ApplicationDbContext ctx, string table, string column, string definition)
        {
            var conn = ctx.Database.GetDbConnection();
            if (conn.State != System.Data.ConnectionState.Open) await conn.OpenAsync();
            using var checkCmd = conn.CreateCommand();
            checkCmd.CommandText = $"PRAGMA table_info(\"{table}\");";
            bool exists = false;
            using (var reader = await checkCmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    if (string.Equals(reader["name"]?.ToString(), column, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
            }
            if (!exists)
            {
                using var alterCmd = conn.CreateCommand();
                alterCmd.CommandText = $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {definition};";
                await alterCmd.ExecuteNonQueryAsync();
            }
        }

        await EnsureSqliteColumnAsync(db, "MentorshipRequests", "TargetCareerTitle", "TEXT NULL");
        await EnsureSqliteColumnAsync(db, "MentorshipRequests", "PreferredDate", "TEXT NULL");
        await EnsureSqliteColumnAsync(db, "MentorshipRequests", "PreferredTime", "TEXT NULL");
        await EnsureSqliteColumnAsync(db, "Notifications", "Category", "TEXT NOT NULL DEFAULT 'System'");
        await EnsureSqliteColumnAsync(db, "Notifications", "Priority", "TEXT NOT NULL DEFAULT 'Normal'");
        await EnsureSqliteColumnAsync(db, "Notifications", "SenderUserId", "TEXT NULL");
        await EnsureSqliteColumnAsync(db, "Notifications", "RelatedEntityType", "TEXT NULL");
        await EnsureSqliteColumnAsync(db, "Notifications", "RelatedEntityId", "INTEGER NULL");
        await EnsureSqliteColumnAsync(db, "Notifications", "IsArchived", "INTEGER NOT NULL DEFAULT 0");
        await EnsureSqliteColumnAsync(db, "Notifications", "ReadAt", "TEXT NULL");
        await EnsureSqliteColumnAsync(db, "StudentSkillScores", "EvidenceSource", "TEXT NOT NULL DEFAULT 'AssessmentVerified'");
        await EnsureSqliteColumnAsync(db, "StudentSkillScores", "VerificationNote", "TEXT NULL");
        await EnsureSqliteColumnAsync(db, "StudentSkillScores", "AssessmentScore", "INTEGER NOT NULL DEFAULT 0");
        await EnsureSqliteColumnAsync(db, "StudentSkillScores", "ResumeScore", "INTEGER NOT NULL DEFAULT 0");
        await db.Database.ExecuteSqlRawAsync(@"
            UPDATE ""StudentSkillScores"" SET ""AssessmentScore"" = ""Score"" WHERE ""AssessmentScore"" = 0 AND ""Score"" > 0 AND ""EvidenceSource"" NOT IN ('ResumeExtracted','ResumeAnalyzed');
            UPDATE ""StudentSkillScores"" SET ""ResumeScore"" = ""Score"" WHERE ""ResumeScore"" = 0 AND ""Score"" > 0 AND ""EvidenceSource"" IN ('ResumeExtracted','ResumeAnalyzed');
        ");
        await EnsureSqliteColumnAsync(db, "WorkPlanTasks", "SkillName", "TEXT NULL");
        await EnsureSqliteColumnAsync(db, "WorkPlanTasks", "AssignedBy", "TEXT NULL");
        await EnsureSqliteColumnAsync(db, "LearningResources", "PricingType", "TEXT NOT NULL DEFAULT 'Price Not Verified'");
        await EnsureSqliteColumnAsync(db, "LearningResources", "PriceAmount", "REAL NULL");
        await EnsureSqliteColumnAsync(db, "LearningResources", "PriceCurrency", "TEXT NULL");
        await EnsureSqliteColumnAsync(db, "LearningResources", "Category", "TEXT NULL");
        await EnsureSqliteColumnAsync(db, "LearningResources", "HasCertificate", "INTEGER NULL");
        await EnsureSqliteColumnAsync(db, "LearningResources", "Language", "TEXT NULL DEFAULT 'English'");
        await EnsureSqliteColumnAsync(db, "LearningResources", "TargetCareerRoleId", "INTEGER NULL");
        await EnsureSqliteColumnAsync(db, "LearningResources", "AddedByUserId", "TEXT NULL");
        await EnsureSqliteColumnAsync(db, "LearningResources", "AddedByRole", "TEXT NOT NULL DEFAULT 'System'");
        await EnsureSqliteColumnAsync(db, "LearningResources", "LastVerifiedAt", "TEXT NULL");
        await db.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS ""MentorResourceAssignments"" (
                ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_MentorResourceAssignments"" PRIMARY KEY AUTOINCREMENT,
                ""MentorProfileId"" INTEGER NOT NULL,
                ""StudentProfileId"" INTEGER NOT NULL,
                ""LearningResourceId"" INTEGER NOT NULL,
                ""SkillId"" INTEGER NULL,
                ""MentorNote"" TEXT NULL,
                ""Status"" TEXT NOT NULL DEFAULT 'Assigned',
                ""AssignedAt"" TEXT NOT NULL
            );
            UPDATE ""LearningResources"" SET ""PricingType"" = 'Free', ""LastVerifiedAt"" = COALESCE(""LastVerifiedAt"", CURRENT_TIMESTAMP) WHERE ""IsFree"" = 1 AND ""PricingType"" = 'Price Not Verified';
            UPDATE ""LearningResources"" SET ""PricingType"" = 'Free Audit', ""HasCertificate"" = 1, ""LastVerifiedAt"" = COALESCE(""LastVerifiedAt"", CURRENT_TIMESTAMP) WHERE ""IsFree"" = 0 AND ""Provider"" LIKE '%Coursera%' AND ""PricingType"" = 'Price Not Verified';
            UPDATE ""LearningResources"" SET ""Url"" = 'https://www.freecodecamp.org/learn/scientific-computing-with-python/', ""Provider"" = 'freeCodeCamp' WHERE ""Url"" LIKE '%kaggle.com/learn/python%';
            UPDATE ""LearningResources"" SET ""Url"" = 'https://react.dev/learn', ""Provider"" = 'React Official', ""IsFree"" = 1, ""PricingType"" = 'Free' WHERE ""Url"" LIKE '%coursera.org/specializations/full-stack-react%';
            UPDATE ""LearningResources"" SET ""Url"" = 'https://cloud.google.com/learn/training', ""Provider"" = 'Google Cloud', ""IsFree"" = 1, ""PricingType"" = 'Free' WHERE ""Url"" LIKE '%coursera.org/professional-certificates/google-cloud-engineer%';
            UPDATE ""LearningResources"" SET ""Url"" = 'https://www.coursera.org/learn/object-oriented-design' WHERE ""Url"" LIKE '%coursera.org/specializations/design-patterns%';
        ");
        await CareerAI.Data.AssessmentSeeder.SeedComprehensiveAssessmentsAsync(db);

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

        // Strictly 3 roles: Student, Mentor (Career Counsellor), Admin
        string[] roles = ["Student", "Mentor", "Admin"];
        foreach (var role in roles)
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));

        // Normalize any legacy Counsellor role assignments into unified Mentor role
        var legacyCounsellors = await userManager.GetUsersInRoleAsync("Counsellor");
        foreach (var lc in legacyCounsellors)
        {
            await userManager.RemoveFromRoleAsync(lc, "Counsellor");
            if (!await userManager.IsInRoleAsync(lc, "Mentor"))
                await userManager.AddToRoleAsync(lc, "Mentor");
        }

        // Create admin if not exists (Anshika 123@gmail.com)
        string anshikaEmail = "123@gmail.com";
        if (await userManager.FindByEmailAsync(anshikaEmail) == null)
        {
            var admin = new ApplicationUser
            {
                FullName = "Anshika",
                UserName = anshikaEmail,
                Email = anshikaEmail,
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow
            };
            var result = await userManager.CreateAsync(admin, "Admin@123");
            if (result.Succeeded)
                await userManager.AddToRoleAsync(admin, "Admin");
        }

        string adminEmail = "admin@careerai.com";
        if (await userManager.FindByEmailAsync(adminEmail) == null)
        {
            var admin = new ApplicationUser
            {
                FullName = "CareerAI Admin",
                UserName = adminEmail,
                Email = adminEmail,
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow
            };
            var result = await userManager.CreateAsync(admin, "Admin@123");
            if (result.Succeeded)
                await userManager.AddToRoleAsync(admin, "Admin");
        }

        // Create demo mentor if not exists
        string mentorEmail = "mentor@careerai.com";
        if (await userManager.FindByEmailAsync(mentorEmail) == null)
        {
            var mentor = new ApplicationUser
            {
                FullName = "Rahul Sharma",
                UserName = mentorEmail,
                Email = mentorEmail,
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow
            };
            var mResult = await userManager.CreateAsync(mentor, "Mentor@123");
            if (mResult.Succeeded)
            {
                await userManager.AddToRoleAsync(mentor, "Mentor");
                db.MentorProfiles.Add(new CareerAI.Models.MentorProfile
                {
                    UserId = mentor.Id,
                    Company = "TCS",
                    JobTitle = "Senior Software Engineer",
                    YearsOfExperience = 6,
                    Bio = "Experienced software engineer passionate about mentoring students in ASP.NET Core, system design, and career development.",
                    Expertise = "C#,ASP.NET Core,SQL,System Design,REST APIs",
                    Rating = 4.8,
                    IsApproved = true,
                    IsAvailable = true,
                    TotalSessions = 45
                });
                await db.SaveChangesAsync();
            }
        }

        // Create demo student if not exists
        string studentEmail = "student@careerai.com";
        if (await userManager.FindByEmailAsync(studentEmail) == null)
        {
            var student = new ApplicationUser
            {
                FullName = "Anshika Demo",
                UserName = studentEmail,
                Email = studentEmail,
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow
            };
            var sResult = await userManager.CreateAsync(student, "Student@123");
            if (sResult.Succeeded)
            {
                await userManager.AddToRoleAsync(student, "Student");
                var studentProfile = new CareerAI.Models.StudentProfile
                {
                    UserId = student.Id,
                    University = "Delhi Technological University",
                    Degree = "B.Tech",
                    Branch = "Computer Science",
                    GraduationYear = 2026,
                    CGPA = 8.2m,
                    Bio = "Aspiring software engineer with a passion for web development and cloud computing.",
                    Interests = "ASP.NET Core, Cloud, DSA",
                    TargetCareerRoleId = 1
                };
                db.StudentProfiles.Add(studentProfile);
                await db.SaveChangesAsync();

                // Add demo skill scores
                var skillScores = new List<CareerAI.Models.StudentSkillScore>
                {
                    new() { StudentProfileId = studentProfile.Id, SkillId = 1, Score = 75 },  // C#
                    new() { StudentProfileId = studentProfile.Id, SkillId = 5, Score = 68 },  // SQL
                    new() { StudentProfileId = studentProfile.Id, SkillId = 6, Score = 40 },  // ASP.NET
                    new() { StudentProfileId = studentProfile.Id, SkillId = 8, Score = 50 },  // DSA
                    new() { StudentProfileId = studentProfile.Id, SkillId = 9, Score = 45 },  // REST APIs
                    new() { StudentProfileId = studentProfile.Id, SkillId = 10, Score = 65 }, // Git
                    new() { StudentProfileId = studentProfile.Id, SkillId = 11, Score = 30 }, // System Design
                    new() { StudentProfileId = studentProfile.Id, SkillId = 12, Score = 80 }  // OOP
                };
                db.StudentSkillScores.AddRange(skillScores);
                await db.SaveChangesAsync();

                // Calculate gaps
                var gapService = services.GetRequiredService<SkillGapService>();
                await gapService.CalculateAndSaveGapsAsync(studentProfile.Id, 1);
            }
        }

        // Seed additional realistic students so Admin Portal has rich directory data
        var extraStudents = new[]
        {
            new { Email = "rahul.shah@student.edu", Name = "Rahul Shah", Uni = "IIT Bombay", Branch = "Data Science", CareerId = 3, Cgpa = 8.7m },
            new { Email = "meena.gupta@student.edu", Name = "Meena Gupta", Uni = "NIT Trichy", Branch = "Computer Science", CareerId = 8, Cgpa = 7.9m },
            new { Email = "rohit.kumar@student.edu", Name = "Rohit Kumar", Uni = "BITS Pilani", Branch = "Information Tech", CareerId = 5, Cgpa = 8.5m },
            new { Email = "sneha.reddy@student.edu", Name = "Sneha Reddy", Uni = "IIIT Hyderabad", Branch = "Design & HCI", CareerId = 7, Cgpa = 9.1m },
            new { Email = "kavya.nair@student.edu", Name = "Kavya Nair", Uni = "VIT Vellore", Branch = "Artificial Intelligence", CareerId = 3, Cgpa = 8.9m },
            new { Email = "aditya.joshi@student.edu", Name = "Aditya Joshi", Uni = "DTU Delhi", Branch = "Software Engineering", CareerId = 1, Cgpa = 8.1m }
        };
        foreach (var st in extraStudents)
        {
            if (await userManager.FindByEmailAsync(st.Email) == null)
            {
                var u = new ApplicationUser { FullName = st.Name, UserName = st.Email, Email = st.Email, EmailConfirmed = true, CreatedAt = DateTime.UtcNow.AddDays(-12) };
                if ((await userManager.CreateAsync(u, "Student@123")).Succeeded)
                {
                    await userManager.AddToRoleAsync(u, "Student");
                    db.StudentProfiles.Add(new CareerAI.Models.StudentProfile
                    {
                        UserId = u.Id,
                        University = st.Uni,
                        Degree = "B.Tech",
                        Branch = st.Branch,
                        GraduationYear = 2026,
                        CGPA = st.Cgpa,
                        TargetCareerRoleId = st.CareerId,
                        LastActiveAt = DateTime.UtcNow.AddHours(-6)
                    });
                }
            }
        }

        // Seed additional approved mentors & pending mentor applications
        var extraMentors = new[]
        {
            new { Email = "priya.sharma@mentor.edu", Name = "Dr. Priya Sharma", Company = "Google", Title = "Staff Software Engineer", Exp = 8, Expertise = "Full Stack,System Design,DSA,Interviews", Rating = 4.9, Sessions = 124, Approved = true },
            new { Email = "vikram.patel@mentor.edu", Name = "Vikram Patel", Company = "Amazon", Title = "Principal Cloud Architect", Exp = 10, Expertise = "AWS,Docker,Kubernetes,DevOps", Rating = 4.9, Sessions = 156, Approved = true },
            new { Email = "arjun.reddy@mentor.edu", Name = "Arjun Reddy", Company = "Adobe", Title = "UX Design Lead", Exp = 7, Expertise = "Figma,Design Systems,UX Research", Rating = 4.8, Sessions = 93, Approved = true },
            new { Email = "ananya.singh@mentor.edu", Name = "Ananya Singh", Company = "Flipkart", Title = "Senior Product Manager", Exp = 6, Expertise = "Product Strategy,Roadmapping,Analytics", Rating = 4.8, Sessions = 74, Approved = true },
            new { Email = "karan.malhotra@mentor.edu", Name = "Karan Malhotra", Company = "NVIDIA", Title = "Senior ML Engineer", Exp = 6, Expertise = "Python,PyTorch,Deep Learning,MLOps", Rating = 4.9, Sessions = 61, Approved = true },
            new { Email = "ravi.pending@mentor.edu", Name = "Ravi Kumar", Company = "Infosys", Title = "Technical Lead", Exp = 7, Expertise = "Java,Spring Boot,Microservices", Rating = 4.6, Sessions = 0, Approved = false },
            new { Email = "deepika.pending@mentor.edu", Name = "Deepika Nair", Company = "TCS", Title = "Lead Data Analyst", Exp = 5, Expertise = "SQL,Python,Tableau", Rating = 4.7, Sessions = 0, Approved = false },
            new { Email = "aakash.pending@mentor.edu", Name = "Aakash Verma", Company = "IBM", Title = "Cloud Solutions Architect", Exp = 8, Expertise = "Azure,Cloud Security,Terraform", Rating = 4.8, Sessions = 0, Approved = false }
        };
        foreach (var mt in extraMentors)
        {
            if (await userManager.FindByEmailAsync(mt.Email) == null)
            {
                var u = new ApplicationUser { FullName = mt.Name, UserName = mt.Email, Email = mt.Email, EmailConfirmed = true, CreatedAt = DateTime.UtcNow.AddDays(mt.Approved ? -20 : -2) };
                if ((await userManager.CreateAsync(u, "Mentor@123")).Succeeded)
                {
                    await userManager.AddToRoleAsync(u, "Mentor");
                    db.MentorProfiles.Add(new CareerAI.Models.MentorProfile
                    {
                        UserId = u.Id,
                        Company = mt.Company,
                        JobTitle = mt.Title,
                        YearsOfExperience = mt.Exp,
                        Bio = $"{mt.Title} at {mt.Company} mentoring students in {mt.Expertise.Replace(",", ", ")}.",
                        Expertise = mt.Expertise,
                        Rating = mt.Rating,
                        IsApproved = mt.Approved,
                        IsAvailable = true,
                        TotalSessions = mt.Sessions,
                        UpdatedAt = DateTime.UtcNow
                    });
                }
            }
        }
        await db.SaveChangesAsync();

        // Seed initial paid mentorship requests, Razorpay transactions & notifications if empty
        if (!await db.PaymentTransactions.AnyAsync())
        {
            var demoStu = await db.StudentProfiles.Include(s => s.User).FirstOrDefaultAsync();
            var demoMen = await db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.IsApproved);
            var adminUser = await userManager.FindByEmailAsync(adminEmail);

            if (demoStu != null && demoMen != null)
            {
                var req1 = new CareerAI.Models.MentorshipRequest
                {
                    StudentProfileId = demoStu.Id,
                    MentorProfileId = demoMen.Id,
                    AreasOfHelp = "Career Guidance (45 min)",
                    Message = "Looking for guidance on full-stack architecture and interview prep. [Razorpay Paid ₹499]",
                    Status = "Pending",
                    RequestedAt = DateTime.UtcNow.AddHours(-3)
                };
                db.MentorshipRequests.Add(req1);
                await db.SaveChangesAsync();

                db.PaymentTransactions.Add(new CareerAI.Models.PaymentTransaction
                {
                    OrderId = "order_test_910248",
                    PaymentId = "pay_test_774129",
                    Signature = "sig_test_verified",
                    StudentUserId = demoStu.UserId,
                    StudentName = demoStu.User.FullName,
                    MentorProfileId = demoMen.Id,
                    MentorName = demoMen.User.FullName,
                    MentorshipRequestId = req1.Id,
                    SessionType = "Career Guidance (45 min)",
                    PreferredDate = DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-dd"),
                    PreferredTime = "04:00 PM – 05:00 PM",
                    AmountInr = 499,
                    Currency = "INR",
                    Gateway = "Razorpay Test Mode",
                    PaymentMethod = "UPI (success@razorpay)",
                    Status = "Paid",
                    CreatedAt = DateTime.UtcNow.AddHours(-3)
                });

                db.Notifications.Add(new CareerAI.Models.Notification
                {
                    UserId = demoMen.UserId,
                    Title = "New Paid Session Request (₹499)",
                    Message = $"{demoStu.User.FullName} booked a Career Guidance session via Razorpay Test Mode.",
                    Type = "Success",
                    ActionUrl = "mentor-dashboard.html#requests",
                    CreatedAt = DateTime.UtcNow.AddHours(-3)
                });

                if (adminUser != null)
                {
                    db.Notifications.AddRange(
                        new CareerAI.Models.Notification
                        {
                            UserId = adminUser.Id,
                            Title = "3 Mentor Applications Pending Review",
                            Message = "Ravi Kumar, Deepika Nair, and Aakash Verma are awaiting Admin approval.",
                            Type = "Warning",
                            ActionUrl = "admin.html",
                            CreatedAt = DateTime.UtcNow.AddHours(-2)
                        },
                        new CareerAI.Models.Notification
                        {
                            UserId = adminUser.Id,
                            Title = "Razorpay Payment Received (₹499)",
                            Message = $"{demoStu.User.FullName} paid ₹499 for mentorship with {demoMen.User.FullName}.",
                            Type = "Success",
                            ActionUrl = "admin.html",
                            CreatedAt = DateTime.UtcNow.AddHours(-3)
                        }
                    );
                }
                await db.SaveChangesAsync();
            }
        }

        // Seed Work Plan Templates (Admin management) & personalized 30-day Work Plans for students
        if (!await db.WorkPlanTemplates.AnyAsync())
        {
            db.WorkPlanTemplates.AddRange(
                new CareerAI.Models.WorkPlanTemplate { CareerRoleId = 8, Title = "Full Stack Developer 30-Day Intensive", CareerName = "Full Stack Developer", DurationDays = 30, DailyMinutes = 120, Summary = "JavaScript, React, REST APIs, SQL, Authentication, Capstone & Mock Interviews." },
                new CareerAI.Models.WorkPlanTemplate { CareerRoleId = 3, Title = "Data Scientist 30-Day Foundations", CareerName = "Data Scientist", DurationDays = 30, DailyMinutes = 120, Summary = "Python, NumPy, Pandas, Statistics, ML Algorithms, Model Evaluation & Capstone." },
                new CareerAI.Models.WorkPlanTemplate { CareerRoleId = 5, Title = "Cloud & DevOps 30-Day Track", CareerName = "DevOps Engineer", DurationDays = 30, DailyMinutes = 120, Summary = "Linux, Docker, Kubernetes, CI/CD, AWS/Azure Infrastructure & Monitoring." },
                new CareerAI.Models.WorkPlanTemplate { CareerRoleId = 7, Title = "UI/UX Product Design 30-Day Sprint", CareerName = "UI/UX Designer", DurationDays = 30, DailyMinutes = 90, Summary = "User Research, Wireframing, Figma Design Systems, Prototyping & Usability Audits." }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.WorkPlans.AnyAsync())
        {
            var wpService = services.GetRequiredService<WorkPlanService>();
            var primaryStu = await db.StudentProfiles.FirstOrDefaultAsync();
            if (primaryStu != null)
            {
                await wpService.GetOrCreatePlanForStudentAsync(primaryStu.Id, primaryStu.TargetCareerRoleId ?? 8, 2);
            }
            var secondStu = await db.StudentProfiles.Skip(1).FirstOrDefaultAsync();
            if (secondStu != null)
            {
                var p2 = await wpService.GetOrCreatePlanForStudentAsync(secondStu.Id, secondStu.TargetCareerRoleId ?? 3, 2);
                var firstTask = p2.Days.FirstOrDefault()?.Tasks.FirstOrDefault();
                if (firstTask != null)
                {
                    firstTask.Status = "Submitted";
                    firstTask.SubmissionUrl = "https://github.com/rahul-shah/python-fundamentals-lab";
                    firstTask.SubmissionNotes = "Completed all Python data structure exercises and pushed notebook.";
                    await db.SaveChangesAsync();
                    await wpService.RecalculateProgressAsync(p2.Id);
                }
            }
        }

        // Seed database Announcements & Active Mentorship Workspace Conversation for instant cross-portal demo
        if (!await db.Announcements.AnyAsync())
        {
            db.Announcements.AddRange(
                new CareerAI.Models.Announcement { Title = "SIH-1628 & SIH-1666 Evaluation Drive", Audience = "All Users", Body = "School & College Career Counselling assessment models, Daily Work Plans, and SignalR Mentorship Workspace are live.", CreatedAt = DateTime.UtcNow.AddHours(-6) },
                new CareerAI.Models.Announcement { Title = "Full Stack & AI Placement Readiness Check", Audience = "Students Only", Body = "Complete at least 3 days of your personalized 30-day work plan before scheduling your mock interview.", CreatedAt = DateTime.UtcNow.AddHours(-3) }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.MentorshipConversations.AnyAsync())
        {
            var demoStu = await db.StudentProfiles.Include(s => s.User).Include(s => s.TargetCareerRole).FirstOrDefaultAsync(s => s.User.Email == "student@careerai.com");
            var priyaMen = await db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.User.Email == "priya.sharma@mentor.edu");
            var rahulMen = await db.MentorProfiles.Include(m => m.User).FirstOrDefaultAsync(m => m.User.Email == "mentor@careerai.com");
            var rahulStu = await db.StudentProfiles.Include(s => s.User).FirstOrDefaultAsync(s => s.User.Email == "rahul.shah@student.edu");

            var activeMentor = rahulMen ?? priyaMen;
            if (demoStu != null && activeMentor != null)
            {
                var accReq = new CareerAI.Models.MentorshipRequest
                {
                    StudentProfileId = demoStu.Id,
                    MentorProfileId = activeMentor.Id,
                    AreasOfHelp = "Full Stack Architecture & Daily Work Plan",
                    TargetCareerTitle = demoStu.TargetCareerRole?.Title ?? "Full Stack Developer",
                    PreferredDate = DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-dd"),
                    PreferredTime = "05:00 PM – 06:00 PM",
                    Message = "Looking for structured guidance on my 30-day roadmap and code review feedback.",
                    Status = "Accepted",
                    MentorResponse = "Excited to mentor you! Workspace and calendar are now active.",
                    RequestedAt = DateTime.UtcNow.AddDays(-2),
                    RespondedAt = DateTime.UtcNow.AddDays(-1)
                };
                db.MentorshipRequests.Add(accReq);
                await db.SaveChangesAsync();

                var conv = new CareerAI.Models.MentorshipConversation
                {
                    MentorshipRequestId = accReq.Id,
                    StudentProfileId = demoStu.Id,
                    MentorProfileId = activeMentor.Id,
                    Status = "Active",
                    CreatedAt = DateTime.UtcNow.AddDays(-1)
                };
                db.MentorshipConversations.Add(conv);
                await db.SaveChangesAsync();

                db.ChatMessages.AddRange(
                    new CareerAI.Models.ChatMessage { ConversationId = conv.Id, SenderUserId = demoStu.UserId, SenderRole = "Student", MessageText = "Hi! Thank you for accepting my mentorship request. I have started my 30-day work plan and wanted your advice on REST API project structure.", MessageType = "Text", CreatedAt = DateTime.UtcNow.AddHours(-12), ReadAt = DateTime.UtcNow.AddHours(-11) },
                    new CareerAI.Models.ChatMessage { ConversationId = conv.Id, SenderUserId = activeMentor.UserId, SenderRole = "Mentor", MessageText = "Welcome aboard! Focus on clean repository patterns and SQL indexing first. Propose a slot in the calendar tab whenever you're ready for a review.", MessageType = "Text", CreatedAt = DateTime.UtcNow.AddHours(-10), ReadAt = DateTime.UtcNow.AddHours(-9) }
                );

                var sess = new CareerAI.Models.MentorSession
                {
                    MentorshipRequestId = accReq.Id,
                    MentorProfileId = activeMentor.Id,
                    Topic = "Skill Gap Walkthrough & Architecture Review",
                    ScheduledAt = DateTime.UtcNow.AddDays(2).Date.AddHours(17),
                    DurationMinutes = 45,
                    Status = "Scheduled",
                    MeetingLink = $"https://meet.careerpath.edu/session-{accReq.Id}"
                };
                db.MentorSessions.Add(sess);
                await db.SaveChangesAsync();

                db.SessionProposals.Add(new CareerAI.Models.SessionProposal
                {
                    ConversationId = conv.Id,
                    MentorSessionId = sess.Id,
                    ProposedByUserId = demoStu.UserId,
                    ProposedDate = DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-dd"),
                    ProposedTime = "05:00 PM – 05:45 PM",
                    Topic = "Skill Gap Walkthrough & Architecture Review",
                    DurationMinutes = 45,
                    Status = "Confirmed",
                    Notes = "Confirmed via shared mentorship calendar"
                });

                db.MentorFeedbacks.Add(new CareerAI.Models.MentorFeedback
                {
                    ConversationId = conv.Id,
                    MentorSessionId = sess.Id,
                    StudentProfileId = demoStu.Id,
                    MentorProfileId = activeMentor.Id,
                    Comments = "Strong fundamentals in C# and OOP. Consistent daily task completion.",
                    ImprovementSuggestions = "Prioritize REST API error handling and complete Day 2 System Design tasks.",
                    Rating = 5,
                    CreatedAt = DateTime.UtcNow.AddHours(-5)
                });
                await db.SaveChangesAsync();
            }

            if (rahulStu != null && rahulMen != null && !await db.MentorshipRequests.AnyAsync(r => r.StudentProfileId == rahulStu.Id && r.MentorProfileId == rahulMen.Id))
            {
                db.MentorshipRequests.Add(new CareerAI.Models.MentorshipRequest
                {
                    StudentProfileId = rahulStu.Id,
                    MentorProfileId = rahulMen.Id,
                    AreasOfHelp = "Data Science Portfolio & SQL Tuning",
                    TargetCareerTitle = "Data Scientist",
                    PreferredDate = DateTime.UtcNow.AddDays(3).ToString("yyyy-MM-dd"),
                    PreferredTime = "06:00 PM – 07:00 PM",
                    Message = "Need guidance on transitioning from analytics exercises to production ML pipelines.",
                    Status = "Pending",
                    RequestedAt = DateTime.UtcNow.AddHours(-4)
                });
                await db.SaveChangesAsync();
            }
        }
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "Error during database seeding");
    }
}

app.Run();
