using CareerAI.Data;
using CareerAI.Models;
using Microsoft.EntityFrameworkCore;

namespace CareerAI.Services
{
    public class WorkPlanService
    {
        private readonly ApplicationDbContext _db;

        public WorkPlanService(ApplicationDbContext db)
        {
            _db = db;
        }

        public async Task<WorkPlan> GetOrCreatePlanForStudentAsync(int studentProfileId, int? careerRoleId = null, int dailyHours = 2, bool forceRegenerate = false)
        {
            var existing = await _db.WorkPlans
                .Include(w => w.CareerRole)
                .Include(w => w.Days.OrderBy(d => d.DayNumber))
                    .ThenInclude(d => d.Tasks.OrderBy(t => t.OrderIndex))
                .FirstOrDefaultAsync(w => w.StudentProfileId == studentProfileId && w.Status == "Active");

            if (existing != null && !forceRegenerate)
                return existing;

            if (existing != null && forceRegenerate)
            {
                _db.WorkPlans.Remove(existing);
                await _db.SaveChangesAsync();
            }

            var student = await _db.StudentProfiles
                .Include(s => s.TargetCareerRole)
                .FirstOrDefaultAsync(s => s.Id == studentProfileId);

            int resolvedCareerId = careerRoleId ?? student?.TargetCareerRoleId ?? 1;
            var career = await _db.CareerRoles.FindAsync(resolvedCareerId);
            string careerTitle = career?.Title ?? "Full Stack Developer";

            var plan = new WorkPlan
            {
                StudentProfileId = studentProfileId,
                CareerRoleId = career?.Id ?? 1,
                Title = $"30-Day {careerTitle} Work Plan",
                TotalDays = 30,
                CurrentDay = 1,
                DailyHours = dailyHours > 0 ? dailyHours : 2,
                OverallProgress = 0,
                Status = "Active",
                CreatedByRole = "System",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            var blueprint = Build30DayBlueprint(careerTitle);
            for (int i = 0; i < blueprint.Count; i++)
            {
                var dayDef = blueprint[i];
                int dayNum = i + 1;
                bool isDay1 = dayNum == 1;

                var day = new WorkPlanDay
                {
                    DayNumber = dayNum,
                    Title = dayDef.Title,
                    Objective = dayDef.Objective,
                    EstimatedMinutes = dayDef.Tasks.Sum(t => t.Minutes),
                    Status = isDay1 ? "Available" : "Locked",
                    UnlockedAt = isDay1 ? DateTime.UtcNow : null
                };

                int order = 1;
                foreach (var t in dayDef.Tasks)
                {
                    day.Tasks.Add(new WorkPlanTask
                    {
                        OrderIndex = order++,
                        Title = t.Title,
                        Description = t.Description,
                        EstimatedMinutes = t.Minutes,
                        Priority = t.Priority,
                        TaskType = t.TaskType,
                        ResourceTitle = t.ResourceTitle,
                        ResourceUrl = t.ResourceUrl,
                        RequiresSubmission = t.RequiresSubmission,
                        Status = isDay1 ? "Available" : "Locked",
                        DueDate = DateTime.UtcNow.AddDays(dayNum - 1).ToString("MMM dd, yyyy")
                    });
                }
                plan.Days.Add(day);
            }

            _db.WorkPlans.Add(plan);
            await _db.SaveChangesAsync();

            return await _db.WorkPlans
                .Include(w => w.CareerRole)
                .Include(w => w.Days.OrderBy(d => d.DayNumber))
                    .ThenInclude(d => d.Tasks.OrderBy(t => t.OrderIndex))
                .FirstAsync(w => w.Id == plan.Id);
        }

        public async Task RecalculateProgressAsync(int workPlanId)
        {
            var plan = await _db.WorkPlans
                .Include(w => w.Days)
                    .ThenInclude(d => d.Tasks)
                .FirstOrDefaultAsync(w => w.Id == workPlanId);

            if (plan == null) return;

            var allTasks = plan.Days.SelectMany(d => d.Tasks).ToList();
            if (allTasks.Count == 0)
            {
                plan.OverallProgress = 0;
            }
            else
            {
                int doneCount = allTasks.Count(t => t.Status == "Approved" || t.Status == "Submitted" || t.Status == "Skipped");
                plan.OverallProgress = (int)Math.Round(doneCount * 100.0 / allTasks.Count);
            }

            if (plan.Days.All(d => d.Status == "Completed"))
                plan.Status = "Completed";

            plan.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }

        private record TaskDef(string Title, string Description, int Minutes, string Priority, string TaskType, string ResourceTitle, string ResourceUrl, bool RequiresSubmission = false);
        private record DayDef(string Title, string Objective, List<TaskDef> Tasks);

        private static List<DayDef> Build30DayBlueprint(string careerTitle)
        {
            string tLow = (careerTitle ?? "").ToLowerInvariant();
            bool isData = tLow.Contains("data") || tLow.Contains("ai") || tLow.Contains("ml") || tLow.Contains("analyst");
            bool isCloud = tLow.Contains("cloud") || tLow.Contains("devops") || tLow.Contains("sre");
            bool isSec = tLow.Contains("cyber") || tLow.Contains("security");
            bool isDesign = tLow.Contains("design") || tLow.Contains("ui") || tLow.Contains("ux");
            bool isPm = tLow.Contains("product") || tLow.Contains("manager");

            List<DayDef> fixedDays;
            if (isData)
            {
                fixedDays = new List<DayDef>
                {
                    new("Day 1 – Python Core & Data Types", "Master Python syntax, collections, and list comprehensions.", new()
                    {
                        new("Understand Python variables, lists & dicts", "Review core Python data structures and memory semantics.", 30, "High", "Learning", "Official Python Docs", "https://docs.python.org/3/tutorial/"),
                        new("Write functions, lambdas & comprehensions", "Build reusable functions and clean transformations.", 30, "High", "Learning", "Real Python Guide", "https://realpython.com/"),
                        new("Complete Python & Data Analysis Diagnostic", "Take the 10-question Python & Data Analysis assessment.", 30, "High", "Assessment", "Python Assessment", "take-test.html?id=5")
                    }),
                    new("Day 2 – NumPy & Vectorized Arrays", "Learn fast numerical computing with NumPy.", new()
                    {
                        new("NumPy array creation & broadcasting", "Practice vector operations without Python loops.", 40, "High", "Learning", "NumPy Quickstart", "https://numpy.org/doc/stable/user/quickstart.html"),
                        new("Matrix slicing & aggregations", "Compute means, std, and dot products on 2D tensors.", 40, "Medium", "Practice", "Courses Library", "resources.html"),
                        new("Review SQL & Data Querying", "Verify SQL readiness for analytical workflows.", 40, "Medium", "Assessment", "SQL Diagnostic", "take-test.html?id=2")
                    }),
                    new("Day 3 – Pandas DataFrames & Cleaning", "Clean real-world CSV datasets with Pandas.", new()
                    {
                        new("DataFrames, loc/iloc & filtering", "Select and filter tabular datasets cleanly.", 40, "High", "Learning", "Pandas Docs", "https://pandas.pydata.org/docs/"),
                        new("Handle missing values & group-by aggregations", "Impute nulls and summarize group metrics.", 40, "High", "Practice", "NPTEL Data Science", "resources.html"),
                        new("Submit CSV Exploratory Notebook", "Share GitHub/Colab link for Mentor review.", 40, "High", "Project", "GitHub Submission", "", true)
                    })
                };
            }
            else if (isCloud)
            {
                fixedDays = new List<DayDef>
                {
                    new("Day 1 – Linux, OS & Cloud Architecture Foundations", "Master processes, networking, and core cloud compute models.", new()
                    {
                        new("Understand OS processes, virtual memory & Linux CLI", "Review kernel scheduling, shells, and networking basics.", 35, "High", "Learning", "Operating Systems Course", "resources.html"),
                        new("Explore IaaS, PaaS & Cloud IAM Security", "Study cloud accounts, VPCs, and least-privilege roles.", 40, "High", "Learning", "Azure & AWS Paths", "resources.html"),
                        new("Complete Operating Systems Core Diagnostic", "Take the 10-question OS diagnostic to benchmark fundamentals.", 25, "High", "Assessment", "OS Diagnostic", "take-test.html?id=7")
                    }),
                    new("Day 2 – Docker Containers & Images", "Package applications into reproducible containers.", new()
                    {
                        new("Write multi-stage Dockerfiles & compose stacks", "Build isolated API + DB environments locally.", 45, "High", "Learning", "Docker Get Started", "https://docs.docker.com/get-started/"),
                        new("Practice container logs, volumes & ports", "Debug running containers cleanly.", 35, "Medium", "Practice", "Courses Library", "resources.html"),
                        new("Submit Dockerized App Config", "Share Dockerfile or compose link for Mentor review.", 40, "High", "Project", "Submit Deliverable", "", true)
                    })
                };
            }
            else if (isSec)
            {
                fixedDays = new List<DayDef>
                {
                    new("Day 1 – Security Foundations & OS Hardening", "Learn CIA triad, threat modeling, and OS isolation.", new()
                    {
                        new("Study CIA Triad, OWASP Top 10 & Auth Risks", "Understand SQL injection, XSS, CSRF, and broken access control.", 40, "High", "Learning", "Courses Catalog", "resources.html"),
                        new("Complete Operating Systems Security Check", "Test OS process permissions and memory protection.", 25, "High", "Assessment", "OS Diagnostic", "take-test.html?id=7"),
                        new("Submit Threat Audit Checklist", "Document 5 vulnerabilities and fixes for a sample web app.", 45, "High", "Project", "Submit Checklist", "", true)
                    })
                };
            }
            else if (isDesign || isPm)
            {
                fixedDays = new List<DayDef>
                {
                    new($"Day 1 – {careerTitle} Core Foundations", $"Establish product thinking, user empathy, and structured execution for {careerTitle}.", new()
                    {
                        new("Map Core User Journeys & Problem Framing", "Define user personas, pain points, and measurable success metrics.", 40, "High", "Learning", "Learning Path", "learning-path.html"),
                        new("Review Communication & Analytical Reasoning", "Practice structured tradeoffs and stakeholder clarity.", 35, "Medium", "Practice", "Courses Library", "resources.html"),
                        new("Complete Logical & Analytical Diagnostic", "Benchmark structured reasoning via 10 MCQs.", 25, "High", "Assessment", "Aptitude Diagnostic", "take-test.html?id=6")
                    })
                };
            }
            else
            {
                fixedDays = new List<DayDef>
            {
                new("Day 1 – JavaScript & Core Engineering Setup", $"Build rock-solid coding fundamentals tailored for {careerTitle}.", new()
                {
                    new("Understand variables, types & core control flow", "Master scoping, primitives, references, and modular syntax.", 30, "High", "Learning", "MDN JavaScript Guide", "https://developer.mozilla.org/en-US/docs/Web/JavaScript/Guide"),
                    new("Learn functions, OOP principles & clean architecture", "Practice encapsulation, interfaces, and pure functions.", 30, "High", "Learning", "JavaScript.info", "https://javascript.info/function-expressions"),
                    new("Complete Day 1 Subject Diagnostic (10 MCQs)", "Take a timed 10-question diagnostic to populate Skill Gaps.", 30, "High", "Assessment", "Start Assessment", "take-test.html?id=1")
                }),
                new("Day 2 – Data Structures, Arrays & ES6+", "Manipulate collections and structured JSON payloads cleanly.", new()
                {
                    new("Master map, filter, reduce & destructuring", "Transform arrays declaratively without mutation bugs.", 35, "High", "Learning", "MDN Array Methods", "https://developer.mozilla.org/en-US/docs/Web/JavaScript/Reference/Global_Objects/Array"),
                    new("Practice DSA Complexity & HashMap lookups", "Solve core array and hashing drills.", 35, "Medium", "Practice", "DSA Assessment", "take-test.html?id=3"),
                    new("Complete SQL & Database Diagnostic", "Benchmark query design and relational joins.", 30, "High", "Assessment", "SQL Diagnostic", "take-test.html?id=2")
                }),
                new("Day 3 – Asynchronous JS & REST APIs", "Fetch live API data using Promises and async/await.", new()
                {
                    new("Event loop, Promises & async/await", "Understand microtasks, try/catch error flows, and concurrency.", 40, "High", "Learning", "MDN Async JS", "https://developer.mozilla.org/en-US/docs/Learn/JavaScript/Asynchronous"),
                    new("Consume REST APIs & inspect status codes", "Handle GET/POST requests, headers, and HTTP status codes.", 40, "High", "Practice", "ASP.NET & REST Diagnostic", "take-test.html?id=4"),
                    new("Mini Project: Weather / GitHub API Widget", "Submit your repo link showing working async API fetch.", 40, "High", "Project", "Submit GitHub Repo", "", true)
                }),
                new("Day 4 – React Components & Hooks", "Build modular reactive UI components with state.", new()
                {
                    new("JSX, Props & Component Composition", "Break down a dashboard page into reusable cards.", 40, "High", "Learning", "React Official Docs", "https://react.dev/learn"),
                    new("useState, useEffect & Controlled Forms", "Manage form validation and API loading states.", 40, "High", "Practice", "Full Stack Open", "resources.html"),
                    new("Complete OOP & Clean Architecture Test", "Verify design patterns and SOLID mastery.", 40, "Medium", "Assessment", "OOP Diagnostic", "take-test.html?id=8")
                }),
                new("Day 5 – SQL & Relational Database Design", "Design normalized tables and write fast JOIN queries.", new()
                {
                    new("Primary/Foreign Keys & Normalization (1NF–3NF)", "Model Users, Roles, and Transactions cleanly.", 35, "High", "Learning", "SQLBolt Interactive", "https://sqlbolt.com/"),
                    new("INNER/LEFT JOINs & Group Aggregations", "Write analytical summary queries across 3+ tables.", 45, "High", "Practice", "NPTEL DBMS", "resources.html"),
                    new("Complete SQL Architecture Diagnostic", "Test query optimization and ACID understanding.", 40, "High", "Assessment", "SQL Diagnostic", "take-test.html?id=2")
                }),
                new("Day 6 – Backend REST APIs & Auth", "Build secure server endpoints with validation and RBAC.", new()
                {
                    new("Controllers, DTOs & Dependency Injection", "Keep controllers thin and business logic in Services.", 40, "High", "Learning", "Microsoft ASP.NET Learn", "https://learn.microsoft.com/en-us/aspnet/core/"),
                    new("Role-Based Authorization & Token Verification", "Protect Student, Mentor, and Admin endpoints.", 40, "High", "Practice", "Courses Catalog", "resources.html"),
                    new("Submit REST API CRUD Repo", "Share GitHub repo for Mentor code review.", 40, "High", "Project", "Submit Project", "", true)
                }),
                new("Day 7 – Week 1 Milestone & Mentor Review", "Consolidate Week 1 learnings and prepare for counselling.", new()
                {
                    new("Review Skill Gap Progress & Readiness Delta", "Compare updated competency matrix against Week 1 baseline.", 30, "High", "Learning", "Skill Gap Dashboard", "skill-gap.html"),
                    new("Submit Week 1 Capstone Portfolio Link", "Upload live repo or deployment URL for Mentor feedback.", 50, "High", "Project", "Mentor Review Queue", "", true),
                    new("Book / Prepare 1-on-1 Mentor Sync", "Prepare questions for your Mentor / Career Counsellor.", 40, "Medium", "Learning", "Find Mentors", "mentors.html")
                })
            };
            }

            var topics = new[]
            {
                "Data Structures: Arrays & Hashing",
                "Two Pointers & Sliding Window Drills",
                "Stacks, Queues & Linked Lists",
                "Trees, Recursion & BFS/DFS",
                "Graph Traversal & Shortest Paths",
                "Dynamic Programming Foundations",
                "System Design: Load Balancing & Caching",
                "Database Indexing & Query Tuning",
                "Unit & Integration Testing",
                "Docker Containers & Environment Config",
                "CI/CD Pipelines & Cloud Deployment",
                "Security: OWASP Top 10 & Input Validation",
                "Performance Profiling & Optimization",
                "Week 2 Capstone Project Sprint",
                "Full-Stack Integration Milestone",
                "Behavioral & STAR Interview Practice",
                "Mock Coding Interview Round 1",
                "System Design Case Study: URL Shortener",
                "Resume ATS Optimization & Project Polish",
                "Mock Technical Interview Round 2",
                "Target Role Readiness Reassessment",
                "Final Portfolio Review & Placement Launch",
                "Company-Specific Problem Set",
                "Architecture & Trade-Off Review",
                "Open Source / Capstone Documentation",
                "Final Mentor Sign-Off & Career Report",
                "Job Match & Application Sprint"
            };

            var result = new List<DayDef>(fixedDays);
            int idx = 0;
            while (result.Count < 30)
            {
                int dayNum = result.Count + 1;
                string topic = topics[idx % topics.Length];
                idx++;
                bool hasProject = dayNum % 7 == 0 || dayNum == 30;
                result.Add(new DayDef(
                    $"Day {dayNum} – {topic}",
                    $"Build applied competency in {topic} aligned to {careerTitle}.",
                    new()
                    {
                        new($"Study core concepts: {topic}", $"Review recommended documentation and architecture notes for {topic}.", 40, "High", "Learning", "Curated Resources", "resources.html"),
                        new($"Hands-on practice & drills", $"Apply {topic} through structured coding and scenario exercises.", 40, "Medium", "Practice", "Assessment Center", "assessments.html"),
                        hasProject
                            ? new($"Submit Milestone Deliverable (Day {dayNum})", "Provide GitHub URL or summary notes for Mentor approval.", 40, "High", "Project", "Submit Work", "", true)
                            : new($"Daily Verification Quiz (Day {dayNum})", "Confirm mastery and update readiness progress.", 40, "Medium", "Assessment", "Take Check", "assessments.html")
                    }));
            }

            return result;
        }
    }
}
