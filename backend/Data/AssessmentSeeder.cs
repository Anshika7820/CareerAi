using CareerAI.Models;
using Microsoft.EntityFrameworkCore;

namespace CareerAI.Data
{
    public static class AssessmentSeeder
    {
        public static async Task SeedComprehensiveAssessmentsAsync(ApplicationDbContext db)
        {
            // ─── 1. Ensure Skills Exist ──────────────────────────────────────────
            var osSkill = await db.Skills.FirstOrDefaultAsync(s => s.Name == "Operating Systems");
            if (osSkill == null)
            {
                osSkill = new Skill
                {
                    Name = "Operating Systems",
                    Category = "Technical",
                    Description = "Process management, virtual memory, paging, concurrency, and OS internals",
                    Icon = "fa-microchip"
                };
                db.Skills.Add(osSkill);
                await db.SaveChangesAsync();
            }

            var cppSkill = await db.Skills.FirstOrDefaultAsync(s => s.Name == "C++");
            if (cppSkill == null)
            {
                cppSkill = new Skill
                {
                    Name = "C++",
                    Category = "Technical",
                    Description = "C++ programming, pointers, references, memory management, and STL",
                    Icon = "fa-code"
                };
                db.Skills.Add(cppSkill);
                await db.SaveChangesAsync();
            }

            var javaSkill = await db.Skills.FirstOrDefaultAsync(s => s.Name == "Java");
            var pythonSkill = await db.Skills.FirstOrDefaultAsync(s => s.Name == "Python");
            var oopSkill = await db.Skills.FirstOrDefaultAsync(s => s.Name == "OOP");
            var sqlSkill = await db.Skills.FirstOrDefaultAsync(s => s.Name == "SQL");

            // ─── 2. Ensure Career Requirements for Role 1 (Software Engineer) ───
            var seRole = await db.CareerRoles.FirstOrDefaultAsync(c => c.Id == 1 || c.Title.Contains("Software"));
            if (seRole != null)
            {
                if (!await db.CareerSkillRequirements.AnyAsync(r => r.CareerRoleId == seRole.Id && r.SkillId == osSkill.Id))
                {
                    db.CareerSkillRequirements.Add(new CareerSkillRequirement
                    {
                        CareerRoleId = seRole.Id,
                        SkillId = osSkill.Id,
                        RequiredLevel = 75,
                        Priority = "High"
                    });
                }
                if (!await db.CareerSkillRequirements.AnyAsync(r => r.CareerRoleId == seRole.Id && r.SkillId == cppSkill.Id))
                {
                    db.CareerSkillRequirements.Add(new CareerSkillRequirement
                    {
                        CareerRoleId = seRole.Id,
                        SkillId = cppSkill.Id,
                        RequiredLevel = 70,
                        Priority = "Medium"
                    });
                }
                await db.SaveChangesAsync();
            }

            // ─── 3. Seed Operating Systems Core Diagnostic (Assessment) ─────────
            var osAssessment = await db.Assessments.Include(a => a.Questions).FirstOrDefaultAsync(a => a.Title.Contains("Operating Systems"));
            if (osAssessment == null)
            {
                osAssessment = new Assessment
                {
                    Title = "Operating Systems Core Diagnostic",
                    Description = "Comprehensive evaluation covering process scheduling, virtual memory, paging, deadlocks, and synchronization.",
                    CareerRoleId = seRole?.Id,
                    Category = "Technical",
                    Difficulty = "Intermediate",
                    DurationMinutes = 25,
                    IsActive = true
                };
                db.Assessments.Add(osAssessment);
                await db.SaveChangesAsync();
            }

            if (!await db.Questions.AnyAsync(q => q.AssessmentId == osAssessment.Id))
            {
                var osQuestions = new List<(string text, (string opt, bool isCorrect)[] opts)>
                {
                    ("Which CPU scheduling algorithm is inherently preemptive and allocates fixed time slices (quanta) to processes?", new[] {
                        ("First-Come, First-Served (FCFS)", false),
                        ("Round Robin (RR)", true),
                        ("Non-preemptive Shortest Job First", false),
                        ("Priority Scheduling without preemption", false)
                    }),
                    ("In virtual memory management, what causes a 'Page Fault'?", new[] {
                        ("The requested memory page is not currently resident in physical RAM", true),
                        ("An invalid CPU privilege instruction was executed", false),
                        ("A parity error occurred on the system memory bus", false),
                        ("A TLB cache hit occurred with the dirty bit enabled", false)
                    }),
                    ("Which of the following is NOT one of Coffman's four conditions required for a Deadlock to occur?", new[] {
                        ("Mutual Exclusion", false),
                        ("Hold and Wait", false),
                        ("Preemption allowed by the operating system", true),
                        ("Circular Wait", false)
                    }),
                    ("What is the primary architectural difference between a Mutex and a Counting Semaphore?", new[] {
                        ("A Mutex has ownership and can only be unlocked by the thread that acquired it", true),
                        ("Semaphores can only hold values of 0 and 1", false),
                        ("Mutexes can only be implemented in hardware registers", false),
                        ("Semaphores prevent priority inversion automatically", false)
                    }),
                    ("Why is context switching between two threads in the same process faster than between two distinct processes?", new[] {
                        ("Threads share the same virtual address space, avoiding TLB flushing", true),
                        ("Threads execute on different CPU clock frequencies", false),
                        ("Threads do not use hardware registers", false),
                        ("Processes execute exclusively in user mode", false)
                    }),
                    ("Which disk scheduling algorithm moves the head across the disk servicing requests and reverses direction (the elevator algorithm)?", new[] {
                        ("First-Come, First-Served (FCFS)", false),
                        ("Shortest Seek Time First (SSTF)", false),
                        ("SCAN Scheduling", true),
                        ("LOOK Scheduling", false)
                    }),
                    ("What occurs during 'Thrashing' in an operating system?", new[] {
                        ("CPU spends more time swapping pages into and out of memory than executing processes", true),
                        ("Hard disk blocks become permanently corrupted", false),
                        ("Deadlock occurs across all system worker threads", false),
                        ("Kernel stack memory overflows into user space", false)
                    }),
                    ("What does the POSIX fork() system call return to the parent process upon successful execution?", new[] {
                        ("0", false),
                        ("The Process ID (PID) of the newly spawned child process", true),
                        ("-1", false),
                        ("The memory pointer to the child PCB", false)
                    }),
                    ("Which memory management technique eliminates external fragmentation by allocating fixed-size physical frames?", new[] {
                        ("Contiguous Dynamic Relocation", false),
                        ("Paging", true),
                        ("Variable Partitioning", false),
                        ("Segmentation without paging", false)
                    }),
                    ("In Dijkstra's Banker's Algorithm, what characterizes a 'Safe State'?", new[] {
                        ("There exists at least one order of process execution that avoids deadlock entirely", true),
                        ("All resources are currently 100% utilized by active processes", false),
                        ("No process can ever request additional resources", false),
                        ("All processes have finished execution", false)
                    })
                };

                int qIndex = 1;
                foreach (var item in osQuestions)
                {
                    var q = new Question
                    {
                        AssessmentId = osAssessment.Id,
                        SkillId = osSkill.Id,
                        QuestionText = item.text,
                        QuestionType = "MCQ",
                        Difficulty = "Medium",
                        Points = 1,
                        OrderIndex = qIndex++
                    };
                    db.Questions.Add(q);
                    await db.SaveChangesAsync();

                    int optIndex = 1;
                    foreach (var opt in item.opts)
                    {
                        db.QuestionOptions.Add(new QuestionOption
                        {
                            QuestionId = q.Id,
                            OptionText = opt.opt,
                            IsCorrect = opt.isCorrect,
                            OrderIndex = optIndex++
                        });
                    }
                }
                await db.SaveChangesAsync();
            }

            // ─── 4. Seed Object-Oriented Programming (OOP) Deep Dive ────────────
            var oopAssessment = await db.Assessments.Include(a => a.Questions).FirstOrDefaultAsync(a => a.Title.Contains("OOP Deep Dive") || a.Title.Contains("Object-Oriented Programming"));
            if (oopAssessment == null)
            {
                oopAssessment = new Assessment
                {
                    Title = "Object-Oriented Programming (OOP) Deep Dive",
                    Description = "Mastery evaluation of SOLID principles, design patterns (Factory, Observer, Singleton), dynamic dispatch, and encapsulation.",
                    CareerRoleId = seRole?.Id,
                    Category = "Technical",
                    Difficulty = "Intermediate",
                    DurationMinutes = 25,
                    IsActive = true
                };
                db.Assessments.Add(oopAssessment);
                await db.SaveChangesAsync();
            }

            if (!await db.Questions.AnyAsync(q => q.AssessmentId == oopAssessment.Id))
            {
                var oopQuestions = new List<(string text, (string opt, bool isCorrect)[] opts)>
                {
                    ("Which SOLID principle is violated when a client class is forced to depend on interface methods it does not use?", new[] {
                        ("Single Responsibility Principle", false),
                        ("Interface Segregation Principle (ISP)", true),
                        ("Liskov Substitution Principle", false),
                        ("Dependency Inversion Principle", false)
                    }),
                    ("How does dynamic polymorphism (runtime method overriding) execute in C++ and Java?", new[] {
                        ("Via Virtual Method Tables (VTables) and function pointers resolved at runtime", true),
                        ("Through compile-time inline macro expansion", false),
                        ("By copying derived class bytecode into base class memory", false),
                        ("By restricting methods to static dispatch", false)
                    }),
                    ("What is the core intent of the Gang of Four 'Observer' behavioral design pattern?", new[] {
                        ("Ensure a class has exactly one shared global instance", false),
                        ("Define a one-to-many dependency where state changes automatically notify all observers", true),
                        ("Decouple an abstraction from its implementation so both can vary independently", false),
                        ("Encapsulate request execution into standalone command objects", false)
                    }),
                    ("What architectural risk does the principle 'Favor Composition over Inheritance' primarily mitigate?", new[] {
                        ("Fragile base class problem and tight coupling in deep class hierarchies", true),
                        ("Compilation latency in large enterprise solutions", false),
                        ("Dynamic memory allocation on the managed heap", false),
                        ("Missing access modifiers on interface contracts", false)
                    }),
                    ("Which design pattern provides an interface for creating families of related or dependent objects without specifying concrete classes?", new[] {
                        ("Abstract Factory Pattern", true),
                        ("Singleton Pattern", false),
                        ("Adapter Pattern", false),
                        ("Decorator Pattern", false)
                    }),
                    ("What is the fundamental difference between an Abstract Class and an Interface?", new[] {
                        ("An abstract class can maintain internal state/fields and partial implementations; an interface defines a contract", true),
                        ("Interfaces can be directly instantiated with the 'new' keyword", false),
                        ("Abstract classes are prohibited from defining constructors", false),
                        ("Classes can inherit from multiple abstract classes in Java and C#", false)
                    }),
                    ("In a thread-safe Singleton implementation, why is 'Double-Checked Locking' utilized?", new[] {
                        ("To avoid synchronization lock overhead once the instance has already been initialized", true),
                        ("To instantiate two duplicate instances for backup redundancy", false),
                        ("To prevent garbage collection of static class instances", false),
                        ("To encrypt the singleton memory allocation", false)
                    }),
                    ("What distinguishes Encapsulation from Abstraction?", new[] {
                        ("Encapsulation bundles data and hides internal state; Abstraction exposes essential behavior while hiding implementation details", true),
                        ("Abstraction is only for variables; encapsulation is only for functions", false),
                        ("Encapsulation applies solely to public API endpoints", false),
                        ("Both terms describe identical compiler optimizations", false)
                    }),
                    ("What distinguishes a Deep Copy from a Shallow Copy of an object graph?", new[] {
                        ("A Deep Copy recursively clones all referenced child objects into distinct memory addresses", true),
                        ("A Shallow Copy clones referenced child objects while deep copy only copies pointers", false),
                        ("A Deep Copy alters the source object's virtual method table", false),
                        ("A Shallow Copy writes serialized bytes directly to persistent disk", false)
                    }),
                    ("Under the Open/Closed Principle (OCP), what does 'Closed for Modification' signify?", new[] {
                        ("Tested, working classes should not be modified to add new features; extend functionality via inheritance or polymorphism", true),
                        ("Source code files must have read-only file permissions applied", false),
                        ("Subclasses are forbidden from overriding base methods", false),
                        ("The class must be declared sealed or final", false)
                    })
                };

                int qIndex = 1;
                foreach (var item in oopQuestions)
                {
                    var q = new Question
                    {
                        AssessmentId = oopAssessment.Id,
                        SkillId = oopSkill?.Id,
                        QuestionText = item.text,
                        QuestionType = "MCQ",
                        Difficulty = "Medium",
                        Points = 1,
                        OrderIndex = qIndex++
                    };
                    db.Questions.Add(q);
                    await db.SaveChangesAsync();

                    int optIndex = 1;
                    foreach (var opt in item.opts)
                    {
                        db.QuestionOptions.Add(new QuestionOption
                        {
                            QuestionId = q.Id,
                            OptionText = opt.opt,
                            IsCorrect = opt.isCorrect,
                            OrderIndex = optIndex++
                        });
                    }
                }
                await db.SaveChangesAsync();
            }

            // ─── 5. Seed Java, C++ & Python Programming & Coding MCQs (Assessment 9) ───
            var codeAssessment = await db.Assessments.Include(a => a.Questions).FirstOrDefaultAsync(a => a.Id == 9 || a.Title.Contains("Polyglot") || a.Title.Contains("Java, C++"));
            if (codeAssessment == null)
            {
                codeAssessment = new Assessment
                {
                    Title = "Java, C++ & Python Coding Concepts (MCQ)",
                    Description = "10 subject-specific MCQs covering Java Collections, C++ STL & pointers, and Python algorithms.",
                    CareerRoleId = seRole?.Id,
                    Category = "Technical",
                    Difficulty = "Intermediate",
                    DurationMinutes = 25,
                    IsActive = true
                };
                db.Assessments.Add(codeAssessment);
                await db.SaveChangesAsync();
            }

            var existing9Qs = await db.Questions.Where(q => q.AssessmentId == codeAssessment.Id).ToListAsync();
            if (existing9Qs.Count != 10 || existing9Qs.Any(q => q.QuestionType != "MCQ"))
            {
                if (existing9Qs.Any())
                {
                    var oldQIds = existing9Qs.Select(q => q.Id).ToList();
                    var oldCases = await db.QuestionTestCases.Where(tc => oldQIds.Contains(tc.QuestionId)).ToListAsync();
                    var oldOpts = await db.QuestionOptions.Where(o => oldQIds.Contains(o.QuestionId)).ToListAsync();
                    var oldAns = await db.AssessmentAnswers.Where(aa => oldQIds.Contains(aa.QuestionId)).ToListAsync();
                    db.AssessmentAnswers.RemoveRange(oldAns);
                    db.QuestionTestCases.RemoveRange(oldCases);
                    db.QuestionOptions.RemoveRange(oldOpts);
                    db.Questions.RemoveRange(existing9Qs);
                    await db.SaveChangesAsync();
                }

                codeAssessment.Title = "Java, C++ & Python Coding Concepts (MCQ)";
                codeAssessment.Description = "10 subject-specific MCQs covering Java Collections, C++ STL & memory, and Python algorithms.";
                codeAssessment.DurationMinutes = 25;
                codeAssessment.Difficulty = "Intermediate";

                var polyQuestions = new List<(int? skillId, string text, (string opt, bool isCorrect)[] opts)>
                {
                    (javaSkill?.Id, "In Java, what is the average time complexity of contains() and add() on a HashSet<Integer>?", new[] { ("O(1)", true), ("O(log N)", false), ("O(N)", false), ("O(N log N)", false) }),
                    (javaSkill?.Id, "Why is StringBuilder preferred over concatenating String objects with '+' inside a Java loop?", new[] { ("StringBuilder modifies an internal mutable char buffer, avoiding O(N^2) immutable String copies", true), ("StringBuilder automatically persists strings to SQL", false), ("Java String uses 32-bit pointers whereas StringBuilder uses 8-bit", false), ("String concatenation throws CheckedException inside loops", false) }),
                    (javaSkill?.Id, "What happens when a Java ArrayList exceeds its internal array capacity during add()?", new[] { ("A new larger array (~1.5x) is allocated and elements are copied over in O(N), yielding amortized O(1)", true), ("An OutOfBoundsException is immediately thrown", false), ("It silently converts into a LinkedList", false), ("Old elements at index 0 are overwritten", false) }),
                    (cppSkill.Id, "In C++, what is the key difference between std::map and std::unordered_map?", new[] { ("std::map uses a balanced Red-Black tree (O(log N), ordered); std::unordered_map uses hashing (O(1) avg, unordered)", true), ("std::unordered_map sorts keys alphabetically at compile time", false), ("std::map forbids duplicate keys whereas unordered_map allows them", false), ("std::unordered_map cannot store integer values", false) }),
                    (cppSkill.Id, "Why should large C++ objects (e.g., const vector<int>& nums) be passed by const reference to functions?", new[] { ("To avoid expensive deep copies while guaranteeing the function cannot mutate the caller's vector", true), ("Because C++ vectors cannot be passed by value", false), ("To store the vector inside CPU L1 cache registers", false), ("To disable bounds checking in the compiler", false) }),
                    (cppSkill.Id, "What does RAII (Resource Acquisition Is Initialization) guarantee in modern C++ (e.g., std::unique_ptr)?", new[] { ("Resources acquired in a constructor are deterministically released when the object's destructor runs on scope exit", true), ("Garbage collection sweeps unused heap pointers every 10 seconds", false), ("Memory is allocated only on the stack without destructors", false), ("Exceptions terminate before destructors run", false) }),
                    (pythonSkill?.Id, "What does collections.Counter('anagram') == collections.Counter('nagaram') evaluate to in Python and in what time?", new[] { ("True in O(N) linear time", true), ("False because key insertion order differs", false), ("True in O(N^2) quadratic time", false), ("TypeError because strings are immutable", false) }),
                    (pythonSkill?.Id, "What is the time complexity of checking membership `x in my_set` vs `x in my_list` in Python?", new[] { ("O(1) average for set (hash table) vs O(N) linear scan for list", true), ("O(N) for both set and list", false), ("O(log N) for set vs O(1) for list", false), ("O(N log N) for set vs O(N) for list", false) }),
                    (pythonSkill?.Id, "Which Python data structure from the standard library gives O(1) append and popleft() from both ends?", new[] { ("collections.deque", true), ("list", false), ("tuple", false), ("frozenset", false) }),
                    (javaSkill?.Id, "If two objects in Java return true for a.equals(b), what must be true about their hashCode() values?", new[] { ("a.hashCode() MUST equal b.hashCode() for hash-based collections like HashMap/HashSet to work", true), ("a.hashCode() must differ from b.hashCode()", false), ("equals() ignores hashCode() inside HashMap", false), ("hashCode() is only called for primitive ints", false) })
                };
                await SeedMcqListAsync(db, codeAssessment.Id, polyQuestions);
            }

            // ─── 5B. Seed Subject-Specific 10 MCQs for DSA (3), ASP.NET Core & REST APIs (4), Python & Data Analysis (5), Aptitude (6) ───
            var dsaSkill = await db.Skills.FirstOrDefaultAsync(s => s.Name.Contains("Data Structures"));
            var apiSkill = await db.Skills.FirstOrDefaultAsync(s => s.Name == "REST APIs");
            var aspSkill = await db.Skills.FirstOrDefaultAsync(s => s.Name == "ASP.NET Core");
            var statsSkill = await db.Skills.FirstOrDefaultAsync(s => s.Name.Contains("Statistics"));
            var logicSkill = await db.Skills.FirstOrDefaultAsync(s => s.Name.Contains("Logical Reasoning"));
            var probSkill = await db.Skills.FirstOrDefaultAsync(s => s.Name.Contains("Problem Solving"));

            var dsaAssessment = await db.Assessments.FirstOrDefaultAsync(a => a.Id == 3 || a.Title.Contains("Data Structures"));
            if (dsaAssessment != null && !await db.Questions.AnyAsync(q => q.AssessmentId == dsaAssessment.Id))
            {
                await SeedMcqListAsync(db, dsaAssessment.Id, new List<(int?, string, (string, bool)[])>
                {
                    (dsaSkill?.Id, "What is the worst-case time complexity of Binary Search on a sorted array of N elements?", new[] { ("O(log N)", true), ("O(1)", false), ("O(N)", false), ("O(N log N)", false) }),
                    (dsaSkill?.Id, "Which data structure operates in FIFO (First-In, First-Out) order and powers Breadth-First Search (BFS)?", new[] { ("Queue", true), ("Stack", false), ("Binary Heap", false), ("Trie", false) }),
                    (dsaSkill?.Id, "Which tree traversal prints all node values of a Binary Search Tree (BST) in ascending sorted order?", new[] { ("In-order traversal (Left -> Root -> Right)", true), ("Pre-order traversal", false), ("Post-order traversal", false), ("Level-order BFS traversal", false) }),
                    (dsaSkill?.Id, "Which sorting algorithm guarantees O(N log N) worst-case time complexity without relying on random pivot selection?", new[] { ("Merge Sort", true), ("Quick Sort (naive last-element pivot)", false), ("Bubble Sort", false), ("Insertion Sort", false) }),
                    (dsaSkill?.Id, "How does Floyd's Cycle Detection (Tortoise & Hare) algorithm detect a loop in a singly linked list?", new[] { ("A slow pointer moves 1 step and a fast pointer moves 2 steps; if they meet, a cycle exists in O(1) extra space", true), ("It sorts all node values in O(N log N)", false), ("It allocates a matrix of visited edges in O(V^2) space", false), ("It deletes the tail pointer every iteration", false) }),
                    (dsaSkill?.Id, "Which data structure best supports O(1) push, pop, peek, and tracking function call frames / balanced parentheses?", new[] { ("Stack", true), ("Min-Heap", false), ("Hash Set", false), ("Adjacency Matrix", false) }),
                    (dsaSkill?.Id, "What two properties indicate a problem can be solved effectively using Dynamic Programming (DP)?", new[] { ("Optimal substructure and overlapping subproblems", true), ("Strictly greedy local choices without recursion", false), ("Sorted input and circular pointers", false), ("Zero base cases and infinite graph edges", false) }),
                    (dsaSkill?.Id, "What is the time complexity to insert or find the minimum element in a Binary Min-Heap of size N?", new[] { ("O(log N) for insert, O(1) for peek min", true), ("O(N) for both insert and peek min", false), ("O(1) for insert, O(N) for delete min", false), ("O(N^2) for heapify", false) }),
                    (dsaSkill?.Id, "Which algorithm finds shortest paths from a single source in a weighted graph with non-negative edge weights?", new[] { ("Dijkstra's Algorithm", true), ("Kruskal's MST Algorithm", false), ("Depth-First Search (DFS) alone", false), ("Topological Sort", false) }),
                    (dsaSkill?.Id, "What problem does a Trie (Prefix Tree) optimize compared to a standard HashSet?", new[] { ("Fast O(L) autocomplete prefix lookups over dictionary strings of length L", true), ("Constant-time matrix multiplication", false), ("O(1) random indexing into floating-point arrays", false), ("Thread locking across OS kernels", false) })
                });
            }

            var aspAssessment = await db.Assessments.FirstOrDefaultAsync(a => a.Id == 4 || a.Title.Contains("REST APIs"));
            if (aspAssessment != null && !await db.Questions.AnyAsync(q => q.AssessmentId == aspAssessment.Id))
            {
                await SeedMcqListAsync(db, aspAssessment.Id, new List<(int?, string, (string, bool)[])>
                {
                    (aspSkill?.Id, "In ASP.NET Core Dependency Injection, which lifetime creates one instance per HTTP request and is ideal for DbContext?", new[] { ("AddScoped", true), ("AddSingleton", false), ("AddTransient for global state", false), ("AddStatic", false) }),
                    (apiSkill?.Id, "Which HTTP status code is most appropriate when a POST request creates a new resource and returns its URI?", new[] { ("201 Created", true), ("204 No Content", false), ("304 Not Modified", false), ("409 Conflict", false) }),
                    (apiSkill?.Id, "Which REST HTTP methods should be idempotent (repeating the exact request produces the same server resource state)?", new[] { ("GET, PUT, and DELETE", true), ("POST only", false), ("POST and PATCH", false), ("None; HTTP is stateless", false) }),
                    (aspSkill?.Id, "In ASP.NET Core middleware ordering, where must app.UseAuthentication() and app.UseAuthorization() appear relative to routing & endpoints?", new[] { ("After UseRouting() and BEFORE MapControllers()/endpoint execution", true), ("After app.Run()", false), ("Before builder.Build()", false), ("Inside appsettings.json", false) }),
                    (aspSkill?.Id, "Why should read-only EF Core GET queries use .AsNoTracking()?", new[] { ("It skips change-tracker snapshot overhead, improving read speed and reducing memory usage", true), ("It automatically encrypts SQL connection strings", false), ("It bypasses database indexes", false), ("It forces immediate SQL schema deletion", false) }),
                    (apiSkill?.Id, "When a client accesses an authenticated endpoint WITHOUT valid credentials vs WITH valid credentials lacking the required role, what status codes apply?", new[] { ("401 Unauthorized when unauthenticated; 403 Forbidden when authenticated without required permission", true), ("200 OK and 404 Not Found", false), ("500 Internal Server Error for both", false), ("403 for unauthenticated; 400 for wrong role", false) }),
                    (aspSkill?.Id, "What does the [ApiController] attribute in ASP.NET Core automatically provide?", new[] { ("Automatic HTTP 400 BadRequest responses on invalid ModelState and inferred binding sources", true), ("Automatic database migration on startup", false), ("Client-side React compilation", false), ("Zero-config Razorpay payments", false) }),
                    (apiSkill?.Id, "What causes a browser CORS error during a PUT or JSON POST from http://localhost:3000 to http://localhost:5228?", new[] { ("The API did not allow the browser origin/headers/methods in its preflight OPTIONS CORS response", true), ("SQLite does not allow local TCP sockets", false), ("JSON exceeds 1 KB limit", false), ("The browser disabled HTML5 CSS", false) }),
                    (aspSkill?.Id, "How can ASP.NET Core push real-time notifications from backend controllers to connected browser clients?", new[] { ("Via SignalR Hubs (IHubContext<THub>) over WebSockets/SSE", true), ("By restarting Kestrel on each notification", false), ("Using static HTML meta refresh every 1ms", false), ("Writing XML files directly to C:\\Windows", false) }),
                    (apiSkill?.Id, "Why should API endpoints accept dedicated DTO classes instead of binding EF Core database entities directly?", new[] { ("Prevents over-posting vulnerabilities, decouples persistence schemas from contracts, and avoids circular JSON serialization", true), ("Entity classes cannot have properties in C#", false), ("DTOs automatically compress images", false), ("JSON parsers reject EF Core DbSets", false) })
                });
            }

            var pyAssessment = await db.Assessments.FirstOrDefaultAsync(a => a.Id == 5 || a.Title.Contains("Python & Data"));
            if (pyAssessment != null && !await db.Questions.AnyAsync(q => q.AssessmentId == pyAssessment.Id))
            {
                await SeedMcqListAsync(db, pyAssessment.Id, new List<(int?, string, (string, bool)[])>
                {
                    (pythonSkill?.Id, "What is the fundamental difference between a Python list and a tuple?", new[] { ("A list is mutable (elements can change), whereas a tuple is immutable after creation", true), ("A tuple can only store numbers; a list only stores strings", false), ("Lists use O(1) key lookup while tuples are dictionaries", false), ("Tuples cannot be indexed using []", false) }),
                    (pythonSkill?.Id, "In Pandas, how does df.loc[] differ from df.iloc[]?", new[] { ("loc[] selects rows/columns by label/boolean mask; iloc[] selects strictly by integer position", true), ("iloc[] only works on SQL tables", false), ("loc[] deletes missing values automatically", false), ("Both raise SyntaxError on multi-column DataFrames", false) }),
                    (statsSkill?.Id, "Which Pandas method summarizes grouped categories by computing mean, sum, or count per group?", new[] { ("df.groupby('col').agg(...)", true), ("df.drop_duplicates()", false), ("df.to_json()", false), ("df.melt()", false) }),
                    (statsSkill?.Id, "How does NumPy broadcasting handle adding a 1D array of shape (3,) to a 2D array of shape (4, 3)?", new[] { ("It virtually stretches the (3,) row across all 4 rows element-wise without allocating full copies", true), ("It throws ValueError because shapes are unequal", false), ("It drops the first column of the 2D array", false), ("It transposes the result into (3, 3)", false) }),
                    (statsSkill?.Id, "Why must feature scaling (e.g., StandardScaler) be fit ONLY on the training set before transforming validation/test data?", new[] { ("To prevent data leakage from test statistics into model training", true), ("Because scikit-learn cannot transform NumPy floats twice", false), ("To double the number of rows in the test split", false), ("To convert regression targets into classification labels", false) }),
                    (pythonSkill?.Id, "What does a Python generator function using the `yield` keyword return?", new[] { ("A lazy iterator that produces items one at a time on demand in O(1) memory", true), ("A fully materialized Python set sorted alphabetically", false), ("An HTTP JSON response object", false), ("A compiled C DLL binary", false) }),
                    (pythonSkill?.Id, "Which expression creates a dictionary mapping numbers 1..5 to their squares using Python comprehension?", new[] { ("{x: x**2 for x in range(1, 6)}", true), ("[x -> x^2 for x in 1..5]", false), ("dict(1..5 => x*x)", false), ("(x: x*2 for x in range(5))", false) }),
                    (statsSkill?.Id, "What Pandas calls cleanly inspect missing values and impute numeric nulls with the column median?", new[] { ("df.isna().sum() and df['col'].fillna(df['col'].median())", true), ("df.nulls() and df.remove_nan()", false), ("df.dtypes() and df.sort_values()", false), ("df.head() and df.rename()", false) }),
                    (statsSkill?.Id, "In exploratory data analysis, which chart best reveals linear correlation coefficients across numeric features?", new[] { ("A Correlation Matrix Heatmap (e.g., sns.heatmap(df.corr()))", true), ("A single pie chart of IDs", false), ("A text-only JSON log", false), ("A Gantt schedule bar", false) }),
                    (pythonSkill?.Id, "What happens if mutable object `[ ]` is used as a default function argument (`def add_item(x, items=[]):`)?", new[] { ("The same list instance is shared across all calls that omit `items`, causing unexpected state persistence", true), ("Python resets it to None on every call", false), ("A CompileError prevents the script from loading", false), ("It automatically deep-copies items on return", false) })
                });
            }

            var aptAssessment = await db.Assessments.FirstOrDefaultAsync(a => a.Id == 6 || a.Title.Contains("Logical Reasoning"));
            if (aptAssessment != null && !await db.Questions.AnyAsync(q => q.AssessmentId == aptAssessment.Id))
            {
                await SeedMcqListAsync(db, aptAssessment.Id, new List<(int?, string, (string, bool)[])>
                {
                    (logicSkill?.Id, "Find the next number in the series: 3, 7, 15, 31, 63, ___", new[] { ("127 (each term is 2 * previous + 1)", true), ("95", false), ("125", false), ("131", false) }),
                    (probSkill?.Id, "A developer completes a module in 12 days and a teammate completes it in 24 days. Working together, how many days will they take?", new[] { ("8 days", true), ("10 days", false), ("18 days", false), ("6 days", false) }),
                    (probSkill?.Id, "If an online course is discounted by 20% from ₹1,000 and then taxed at 18% GST on the discounted price, what is the final amount?", new[] { ("₹944", true), ("₹980", false), ("₹960", false), ("₹920", false) }),
                    (logicSkill?.Id, "Statements: All APIs are endpoints. Some endpoints are cached. Which conclusion definitely follows?", new[] { ("Some endpoints are APIs (and we cannot conclude all APIs are cached)", true), ("All APIs are cached", false), ("No API is cached", false), ("All cached endpoints are SQL queries", false) }),
                    (probSkill?.Id, "Two fair six-sided dice are rolled together. What is the probability that the sum of the two faces equals 7?", new[] { ("1/6 (6 favorable outcomes out of 36)", true), ("1/12", false), ("5/36", false), ("1/4", false) }),
                    (probSkill?.Id, "The average score of 5 assessments is 76%. If 4 scores are 70%, 80%, 74%, and 78%, what is the 5th score?", new[] { ("78%", true), ("75%", false), ("82%", false), ("72%", false) }),
                    (logicSkill?.Id, "If 'CODE' is encoded as 'DPEF' (shift +1 per letter), how is 'DATA' encoded?", new[] { ("EBUB", true), ("CZSZ", false), ("EBUC", false), ("DBUB", false) }),
                    (probSkill?.Id, "A train 180 meters long crosses a signal pole in 9 seconds. What is its speed in km/h?", new[] { ("72 km/h", true), ("60 km/h", false), ("54 km/h", false), ("90 km/h", false) }),
                    (logicSkill?.Id, "In a sprint review row of 7 engineers, Priya is 3rd from the left and Rahul is 2nd from the right. How many sit between them?", new[] { ("2", true), ("1", false), ("3", false), ("4", false) }),
                    (probSkill?.Id, "In how many ways can 4 distinct team members be arranged in a 4-slot interview schedule?", new[] { ("24 (4!)", true), ("16", false), ("12", false), ("8", false) })
                });
            }

            await db.SaveChangesAsync();

            // ─── 6. Seed High-Value Skill Recovery Courses (Coursera & NPTEL) ───
            var recoveryCourses = new List<(string title, string desc, string url, string provider, bool isFree, string diff, int hours, int skillId)>
            {
                // Operating Systems
                ("Operating System Fundamentals", "Comprehensive NPTEL university curriculum on process synchronization, memory paging, file systems, and scheduling.", "https://nptel.ac.in/courses/106105214", "IIT Kharagpur / NPTEL", true, "Intermediate", 30, osSkill.Id),
                ("Computer Systems & Operating Systems", "Hardware/software interface, multi-threading, concurrency, and virtual memory virtualization.", "https://www.coursera.org/learn/comparch", "EPFL / Coursera", false, "Advanced", 28, osSkill.Id),

                // OOP Design Patterns
                ("Design Patterns Specialization", "Gang of Four creational, structural, and behavioral patterns with clean software architecture.", "https://www.coursera.org/learn/object-oriented-design", "University of Alberta / Coursera", false, "Advanced", 32, oopSkill?.Id ?? 12),

                // Java
                ("Java Programming & Software Engineering Fundamentals", "Core Java syntax, object-oriented design, collections framework, and algorithmic testing.", "https://www.coursera.org/specializations/java-programming", "Duke University / Coursera", false, "Intermediate", 35, javaSkill?.Id ?? 2),
                ("Programming in Java", "Rigorous NPTEL university program on multithreading, packages, streams, and enterprise Java development.", "https://nptel.ac.in/courses/106105192", "IIT Kharagpur / NPTEL", true, "Intermediate", 30, javaSkill?.Id ?? 2),

                // C++
                ("Coding for Everyone: C and C++ Specialization", "Comprehensive C++ mastery covering pointers, references, memory allocation, templates, and STL.", "https://www.coursera.org/specializations/coding-for-everyone", "UC Santa Cruz / Coursera", false, "Intermediate", 30, cppSkill.Id),
                ("Programming in C++", "In-depth NPTEL curriculum covering object-oriented C++, modern C++11/14 features, and STL algorithms.", "https://nptel.ac.in/courses/106105151", "IIT Kharagpur / NPTEL", true, "Intermediate", 30, cppSkill.Id),

                // Python
                ("Python for Everybody Specialization", "Fundamental data structures, web scraping, SQL databases, and API development with Python.", "https://www.coursera.org/specializations/python", "University of Michigan / Coursera", false, "Beginner", 25, pythonSkill?.Id ?? 3),
                ("The Joy of Computing using Python", "Hands-on problem solving, algorithmic thinking, and scientific libraries in Python.", "https://nptel.ac.in/courses/106106182", "IIT Ropar / NPTEL", true, "Beginner", 30, pythonSkill?.Id ?? 3)
            };

            foreach (var c in recoveryCourses)
            {
                var existingRes = await db.LearningResources.FirstOrDefaultAsync(r => r.Title == c.title);
                if (existingRes == null)
                {
                    existingRes = new LearningResource
                    {
                        Title = c.title,
                        Description = c.desc,
                        Url = c.url,
                        Provider = c.provider,
                        IsFree = c.isFree,
                        Difficulty = c.diff,
                        EstimatedHours = c.hours,
                        ResourceType = "Course"
                    };
                    db.LearningResources.Add(existingRes);
                    await db.SaveChangesAsync();
                }

                if (!await db.ResourceSkillMappings.AnyAsync(m => m.LearningResourceId == existingRes.Id && m.SkillId == c.skillId))
                {
                    db.ResourceSkillMappings.Add(new ResourceSkillMapping
                    {
                        LearningResourceId = existingRes.Id,
                        SkillId = c.skillId
                    });
                }
            }

            await db.SaveChangesAsync();
        }

        private static async Task SeedMcqListAsync(
            ApplicationDbContext db,
            int assessmentId,
            List<(int? skillId, string text, (string opt, bool isCorrect)[] opts)> items)
        {
            int qIndex = 1;
            foreach (var item in items)
            {
                var q = new Question
                {
                    AssessmentId = assessmentId,
                    SkillId = item.skillId,
                    QuestionText = item.text,
                    QuestionType = "MCQ",
                    Difficulty = "Medium",
                    Points = 1,
                    OrderIndex = qIndex++
                };
                db.Questions.Add(q);
                await db.SaveChangesAsync();

                int optIndex = 1;
                foreach (var opt in item.opts)
                {
                    db.QuestionOptions.Add(new QuestionOption
                    {
                        QuestionId = q.Id,
                        OptionText = opt.opt,
                        IsCorrect = opt.isCorrect,
                        OrderIndex = optIndex++
                    });
                }
            }
            await db.SaveChangesAsync();
        }
    }
}
