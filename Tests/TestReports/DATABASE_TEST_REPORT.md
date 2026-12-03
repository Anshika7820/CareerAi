# CareerAI — Database Test Report

**Database Provider Observed:** SQLite (`C:\Users\anshi\Desktop\c#\CareerAI\backend\careerai.db`, tested via isolated copy at `Tests/TestData/isolated_run/careerai.db`)  
**Migration Strategy:** EF Core `EnsureCreated()` + idempotent SQLite `CREATE TABLE IF NOT EXISTS`, `CREATE INDEX IF NOT EXISTS`, and `PRAGMA table_info` column checks in `Program.cs`.

## Database Verification Cases

| Test ID | Module | Test Scenario | Preconditions | Test Steps & Data | Expected Result | Actual Result | Status |
|---|---|---|---|---|---|---|---|
| DB-01 | Schema Completeness | Verify all 31 Identity, Domain, WorkPlan, Workspace, and Audit tables exist | Server initialized `careerai.db` | Query `sqlite_master WHERE type='table'` | All 31 required tables present | All 31 tables verified present | PASS |
| DB-02 | Indexes | Verify query performance indexes on `Notifications`, `ChatMessages`, `SkillGaps`, `StudentSkillScores` | Server initialized | Query `sqlite_master WHERE type='index'` | Indexes exist for `Notifications` and `ChatMessages` | Verified `IX_Notifications_UserId_IsRead_CreatedAt` & `IX_ChatMessages_ConversationId_CreatedAt` | PASS |
| DB-03 | Persistence Across Logout/Login | Student updates University & CGPA, logs out, logs back in | Newly registered student `dbpersist.*@student.edu` | `PUT /api/studentapi/profile` -> `api_login()` -> `GET /api/studentapi/profile` | Updated `University = "IIT Madras"` persists after fresh login | Verified `IIT Madras` returned from fresh session & SQLite row | PASS |
| DB-04 | Non-Destructive Deactivation | Admin suspends user account | Registered student account | `POST /api/admin/users/{id}/toggle` -> inspect SQLite `AspNetUsers` & `StudentProfiles` | `AspNetUsers.IsActive = 0`, profile and historical data remain preserved | Confirmed `IsActive = 0` and `StudentProfiles.University` intact | PASS |
| DB-05 | Cross-Portal Persistence | Mentorship request, conversation, messages, session proposals, feedback & work plan tasks saved to DB | Student + Mentor session | Execute E2E workflow -> verify subsequent portal GETs return updated DB state | Notifications, tasks, messages, feedback persist in SQLite | All records persisted cleanly across Student, Mentor & Admin views | PASS |
| DB-06 | Concurrency | 4 concurrent chat messages posted simultaneously to same conversation | Active `MentorshipConversation` | 4-thread `ThreadPoolExecutor` hitting `POST /api/workspace/conversations/{id}/messages` | All 4 messages persisted with HTTP `200 OK` and zero locking crash | `[200, 200, 200, 200]` observed | PASS |
| DB-07 | SQL Server Migration Note | Verify connection string / provider configuration | Inspect `Program.cs` and `CareerAI.csproj` | Inspect `AddDbContext` options | Configured with SQLite (`Data Source=careerai.db`) locally; SqlServer package present for deployment switch | Accurate documentation recorded | PASS |
