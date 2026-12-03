# CareerAI — End-to-End Test Report

**Test Suites Executed:**
- `Tests/EndToEndTests/test_e2e_workflows.py` (`test_full_cross_portal_e2e_journey_and_performance`)
- `Tests/EndToEndTests/test_playwright_ui.py` (Headless Chromium against live `http://localhost:3000` & `http://localhost:5228`)

| Workflow ID | Scenario | Steps Covered | Latency / Evidence | Status |
|---|---|---|---|---|
| E2E-A | New Student Onboarding Journey | Public Register (`POST /api/auth/register`) -> Login -> Generate 30-day WorkPlan (`< 4000ms`) -> Set Target Career (`Full Stack Developer`) -> Submit Assessment (`80%`) -> Verify Skill Gaps & Readiness update | `200 OK`, WorkPlan response well under latency threshold | PASS |
| E2E-B | Complete Mentorship & Workspace Workflow | Browse Mentors -> Send Request -> Duplicate Guard (`400`) -> Mentor Dashboard sees Request + Gaps -> Accept (`conversationId`) -> 4 Concurrent Chat Messages -> Read Receipts -> Propose Session -> Confirm Session -> Overlap Guard (`400`) -> Mark Completed -> Mentor Feedback + Auto Action Task | `test_full_cross_portal_e2e_journey_and_performance` PASSED (`65.04s` full suite) | PASS |
| E2E-C | Task Submission & Mentor Revision Loop | Student submits task evidence with GitHub URL -> Mentor requests `Needs Revision` -> Student resubmits updated URL -> Mentor approves -> Skill score boosted & Readiness recalculated -> Student receives notifications | Complete revision loop verified in DB & notifications | PASS |
| E2E-D | Admin Catalog & Broadcast Interconnect | Admin creates Career Profile, Assessment Bank, Learning Resource, and Student-only Announcement -> Student receives notifications and updated announcements | Verified cross-portal synchronization | PASS |
| E2E-E | Browser UI Public + Role Redirects (Playwright) | Public pages (`index.html`, `login.html`, `register.html`) render cleanly; unauthenticated direct URL to `admin.html` redirects to `login.html`; zero `pageerror` exceptions | Passed in headless Chromium | PASS |
| E2E-F | Browser UI Student Portal + Responsive Viewports (Playwright) | Sign in as Student -> Role guard blocks `admin.html` -> All 11 Student pages render with Notification Bell -> Open Notification Centre modal -> Resize to Tablet (`768x1024`) & Mobile (`375x812`) cleanly | Passed in headless Chromium with 0 JS errors | PASS |
| E2E-G | Browser UI Mentor & Admin Live Creation (Playwright) | Sign in as Mentor -> Verify all 3 Mentor views & block on `admin.html` -> Sign in as Admin -> Use `+ Add Mentor` modal (`123456` password) -> Immediately visible in `#usersTable` and `#approvedMentorsTable` | Passed in headless Chromium with 0 JS errors | PASS |
