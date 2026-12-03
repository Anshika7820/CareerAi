# CareerPath – Career Guidance & Student Development Portal

An institutional career counselling, diagnostic assessment, and skill-gap intelligence platform inspired by Smart India Hackathon problem statements (SIH-1666 & SIH-1628).

---

## 🏛️ Project Vision & Design Philosophy

CareerPath is designed as an **academic, institutional, student-friendly career portal** rather than an AI-hype dashboard.
- **Design Inspiration:** Established university career portals, modern EdTech learning platforms, and institutional counselling centers.
- **Color Palette:**
  - **Primary:** Deep Navy `#193653`
  - **Secondary:** Muted Green `#527D68`
  - **Background:** Off-White `#F7F8F6`
  - **Card Surface:** Pure White `#FFFFFF`
  - **Accent:** Soft Blue `#E8EFF5`
  - **Text Primary:** Dark Charcoal `#29333D`
  - **Text Muted:** Muted Grey `#737E88`
- **Typography:** Inter with clean hierarchy, subtle borders (`#E2E8F0`), and soft shadows.

---

## 📁 Clean Architecture (Two Folders Only)

The project is structured strictly into **two clean folders** under `CareerAI`:

```
CareerAI/
├── backend/            # ASP.NET Core MVC & RESTful Web API (.NET 10.0)
│   ├── Controllers/    # MVC & REST API Controllers (Jobs, Gaps, Assessments, Mentors, Health)
│   ├── Data/           # EF Core ApplicationDbContext & Comprehensive Seeders
│   ├── Engines/        # Micro-Engines (CompetencyScoringEngine, SandboxExecutionEngine, StudentRiskDetector)
│   ├── Models/         # Database Domain Entities
│   ├── Services/       # Business Logic Services
│   ├── Views/          # ASP.NET Core Razor Views (.cshtml)
│   ├── Dockerfile      # Multi-stage production container for Render deployment
│   ├── render.yaml     # Render Infrastructure-as-Code blueprint
│   └── Program.cs      # ASP.NET Core Startup & Service Pipeline
│
├── frontend/           # Modern Decoupled Web Client (HTML5, Bootstrap 5, Chart.js, Vanilla JS)
│   ├── css/            # Style definitions and institutional theme tokens (style.css)
│   ├── js/             # Universal API Client with 30+ courses & state management (api.js)
│   ├── index.html      # Institutional Landing Page (Academic Hero, Pillars, Process, Footer)
│   ├── dashboard.html  # Student Academic Portal (Readiness Gauge, Competencies, Quick Actions)
│   ├── profile.html    # Complete 10-Section Student Profile with completion gauge & modal
│   ├── career-goal.html# Target Career Goal selector & milestone breakdown
│   ├── assessments.html# Timed Diagnostic Assessment Catalog with categories & benchmarks
│   ├── take-test.html  # Standardized Examination Runner with question palette & sandbox
│   ├── skill-gap.html  # Interactive "What-If" Trajectory Simulator & Gap Matrix
│   ├── learning-path.html # 12-Week Roadmap with dynamic "Bookmarked Courses" integration
│   ├── resources.html  # Course Catalogue with 30+ verified courses, filters & "Save to Path"
│   ├── mentors.html    # Verified Industry & Faculty Mentors with 1-on-1 booking modal
│   ├── mentor-dashboard.html # Mentor Workspace (Pending requests, sessions, student tasks)
│   ├── counsellor.html # Institutional Counsellor Oversight & At-Risk Student Triage (SIH-1666)
│   ├── admin.html      # Admin Control Panel (User Management, Approval Queue, Audit Logs)
│   ├── login.html      # Institutional Single Sign-On / Login
│   ├── register.html   # Student & Mentor Onboarding Registration
│   ├── vercel.json     # Vercel Production deployment configuration
│   └── package.json    # Static server runner & metadata
│
└── .gitignore          # Prevents committing bin, obj, node_modules, temp files
```

---

## 🔑 Demo Credentials (Pre-seeded in SQLite / EF Core)

| Role | Email | Password | Access Rights |
|---|---|---|---|
| **Administrator** | `admin@careerai.com` | `Admin@123` | Full administrative control, user activate/deactivate, mentor approval, audit logs |
| **Administrator** | `123@gmail.com` | `Admin@123` | Secondary Admin Account |
| **Student** | `student@careerai.com` | `Student@123` | Diagnostic tests, profile editing, skill gap simulator, course bookmarks, mentor booking |
| **Mentor / Counsellor**| `mentor@careerai.com` | `Mentor@123` | Mentor workspace, session scheduling, accepting/rejecting student requests, student triage |

---

## 🚀 Easy Deployment Guide

### 1. Backend Deployment (Render)
1. Push this repository to GitHub.
2. In [Render Dashboard](https://dashboard.render.com), click **New +** → **Web Service**.
3. Select your repository.
4. Configure service settings:
   - **Root Directory**: `CareerAI/backend`
   - **Environment**: `Docker`
   - **Plan**: `Free`
   - **Health Check Path**: `/api/health`
5. Click **Create Web Service**. Render automatically runs the multi-stage Docker build, spins up the ASP.NET Core server, and assigns an SSL/HTTPS domain (e.g., `https://careerai-backend.onrender.com`).

### 2. Frontend Deployment (Vercel)
1. In [Vercel Dashboard](https://vercel.com/new), import your repository.
2. In the project setup screen, edit **Root Directory** and select `CareerAI/frontend`.
3. Framework Preset: **Other**.
4. Click **Deploy**. Vercel will deploy all pages to the global Edge CDN in seconds.
5. In `CareerAI/frontend/js/api.js`, update `baseUrl` with your Render backend URL, or call `api.setBaseUrl('https://your-backend.onrender.com')`.

---

## 💻 Local Preview & Verification

Both local preview servers are currently active:

### 1. Frontend Server
- **URL**: [http://localhost:3000](http://localhost:3000)
- **Key Routes**:
  - Landing Page: [http://localhost:3000/index.html](http://localhost:3000/index.html)
  - Student Dashboard: [http://localhost:3000/dashboard.html](http://localhost:3000/dashboard.html)
  - Student Profile: [http://localhost:3000/profile.html](http://localhost:3000/profile.html)
  - Career Goal: [http://localhost:3000/career-goal.html](http://localhost:3000/career-goal.html)
  - Diagnostic Tests: [http://localhost:3000/assessments.html](http://localhost:3000/assessments.html)
  - Examination Runner: [http://localhost:3000/take-test.html](http://localhost:3000/take-test.html)
  - Skill Gap & Simulator: [http://localhost:3000/skill-gap.html](http://localhost:3000/skill-gap.html)
  - 12-Week Roadmap: [http://localhost:3000/learning-path.html](http://localhost:3000/learning-path.html)
  - Course Catalogue: [http://localhost:3000/resources.html](http://localhost:3000/resources.html)
  - Find Mentor: [http://localhost:3000/mentors.html](http://localhost:3000/mentors.html)
  - Mentor Workspace: [http://localhost:3000/mentor-dashboard.html](http://localhost:3000/mentor-dashboard.html)
  - Counsellor Oversight: [http://localhost:3000/counsellor.html](http://localhost:3000/counsellor.html)
  - Admin Control Panel: [http://localhost:3000/admin.html](http://localhost:3000/admin.html)
  - Login: [http://localhost:3000/login.html](http://localhost:3000/login.html)
  - Register: [http://localhost:3000/register.html](http://localhost:3000/register.html)

### 2. Backend Server
- **URL**: [http://localhost:5228](http://localhost:5228)
- **REST Endpoints**:
  - System Health: [http://localhost:5228/api/health](http://localhost:5228/api/health)
  - Target Career Profiles: [http://localhost:5228/api/jobs](http://localhost:5228/api/jobs)
  - Recommended Courses: [http://localhost:5228/api/resources](http://localhost:5228/api/resources)
  - Diagnostic Assessments: [http://localhost:5228/api/assessments](http://localhost:5228/api/assessments)
  - Industry Mentors: [http://localhost:5228/api/mentors](http://localhost:5228/api/mentors)

---

## 🛠️ Testing & Role Feature Checklist

- [x] **Student Features**:
  - Login as `student@careerai.com` / `Student@123`.
  - Top-right universal profile dropdown shows Student avatar, name, and role badge.
  - Profile page (`profile.html`) contains all 10 required sections (Personal, Education, Technical Skills, Soft Skills, Projects, Certifications, Career Preferences, Assessment Summary, Readiness Meter, Resume Upload).
  - Assessment runner (`take-test.html`) features timer, question navigator palette, flag for review, and instant anti-tamper score calculation.
  - Skill Gap analysis (`skill-gap.html`) features live interactive "What-If" slider simulator.
  - Course Catalogue (`resources.html`) has 30+ courses, live search, skill gap filters, and "Save to Path" bookmarks syncing with `learning-path.html`.
  - Mentor booking (`mentors.html`) dispatches consultation requests with datetime slot selection.

- [x] **Mentor / Counsellor Features**:
  - Login as `mentor@careerai.com` / `Mentor@123`.
  - Mentor Workspace (`mentor-dashboard.html`) manages incoming student consultation requests with Accept/Decline actions.
  - Session tracker displays confirmed 1-on-1 dates, video call links, and student notes.
  - Counsellor Oversight (`counsellor.html`) provides predictive early warning triage for at-risk cohorts.

- [x] **Admin Features**:
  - Login as `admin@careerai.com` / `Admin@123`.
  - Admin Portal (`admin.html`) features Section 7 User Management with search, role filters, status filters, activate/deactivate toggles, and CSV user export.
  - Mentor approval queue allows one-click approval or rejection of faculty applications.
  - Immutable audit trail logs all security events with timestamps.
