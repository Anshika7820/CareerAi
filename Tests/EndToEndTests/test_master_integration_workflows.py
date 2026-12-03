import io
import sqlite3
import time
import requests
from conftest import api_login


def test_workflow_1_new_student_journey_and_db_sync(test_server, test_db_path):
    """
    Workflow 1: Register student -> complete profile -> upload resume -> confirm extracted skills
    -> take assessment -> recommendations -> select career -> 0-5 skill gaps -> recommended courses
    -> dynamic roadmap -> daily work plan + dashboard summary.
    """
    ts = int(time.time() * 1000) % 1000000
    email = f"wf1.stu.{ts}@career.edu"

    # 1. Register new student
    reg = requests.post(f"{test_server}/api/auth/register", json={
        "fullName": f"WF1 Student {ts}",
        "email": email,
        "password": "Pass123!",
        "role": "Student",
        "institution": "DTU Delhi",
        "stream": "CSE"
    }, timeout=10)
    assert reg.status_code == 200 and reg.json()["success"] is True

    stu = api_login(test_server, email, "Pass123!")
    hdr = {"Authorization": f"Bearer {stu['token']}"}

    # 2. Update profile
    up = requests.put(f"{test_server}/api/student/profile", json={
        "fullName": f"WF1 Student {ts}",
        "university": "DTU Delhi",
        "degree": "B.Tech",
        "branch": "CSE",
        "cgpa": 8.7,
        "bio": "Aspiring Full Stack & AI Developer",
        "interests": "React, SQL, C#"
    }, headers=hdr, timeout=10)
    assert up.status_code == 200 and up.json()["success"] is True

    # 3. Upload resume -> Confirm extracted skills (ResumeExtracted, capped unverified Level 2)
    resume_txt = b"Skills: JavaScript, React, SQL, Python, Git, C#\nExperience: Built REST APIs."
    res_up = requests.post(
        f"{test_server}/api/student/resume",
        files={"file": ("resume.txt", io.BytesIO(resume_txt), "text/plain")},
        headers=hdr, timeout=10
    )
    assert res_up.status_code == 200 and res_up.json()["verified"] is False
    extracted = [s["name"] for s in res_up.json()["extractedSkills"]]
    assert "React" in extracted and "SQL" in extracted

    conf = requests.post(f"{test_server}/api/student/skills/confirm", json={
        "skills": extracted, "source": "ResumeExtracted", "proficiencyLevel": 2
    }, headers=hdr, timeout=10)
    assert conf.status_code == 200 and conf.json()["updatedCount"] >= 2

    # 4. Take assessment (SQL & Database Architecture = Id 2)
    sub = requests.post(f"{test_server}/api/assessments/submit", json={
        "assessmentId": 2, "correctCount": 9, "totalQuestions": 10, "percentageScore": 90
    }, headers=hdr, timeout=10)
    assert sub.status_code == 200 and sub.json()["success"] is True

    # 5. View career recommendations & select Full Stack Developer (Id 8)
    recs = requests.get(f"{test_server}/api/student/recommendations", headers=hdr, timeout=10)
    assert recs.status_code == 200 and len(recs.json()["recommendations"]) >= 5

    sel = requests.post(f"{test_server}/api/student/career-goal", json={
        "careerRoleId": 8, "regenerateWorkPlan": True
    }, headers=hdr, timeout=10)
    assert sel.status_code == 200 and sel.json()["success"] is True

    # 6. Verify 0-5 skill gaps, plain explanations, suggested courses, roadmap, work plan, summary
    sg = requests.get(f"{test_server}/api/student/skill-gaps", headers=hdr, timeout=10).json()
    assert sg["success"] is True and sg["careerTitle"] == "Full Stack Developer"
    assert len(sg["scaleLegend"]) == 6
    sql_gap = next((g for g in sg["gaps"] if g["name"] == "SQL"), None)
    assert sql_gap is not None
    assert sql_gap["currentProficiency"] == 5 and sql_gap["evidenceSource"] == "AssessmentVerified"
    for g in sg["gaps"]:
        assert 0 <= g["currentProficiency"] <= 5
        assert 1 <= g["requiredProficiency"] <= 5
        assert g["gapLevels"] == max(0, g["requiredProficiency"] - g["currentProficiency"])
        assert g["whyItMatters"] and len(g["actionSteps"]) >= 3

    rc = requests.get(f"{test_server}/api/student/recommended-courses", headers=hdr, timeout=10).json()
    assert rc["success"] is True and len(rc["courses"]) >= 10
    for c in rc["courses"]:
        assert c["pricingType"] in ["Free", "Paid", "Freemium", "Free Audit", "Subscription Required", "Price Not Verified"]
        if c["pricingType"] != "Free":
            assert c["isFree"] is False

    rm = requests.get(f"{test_server}/api/student/learning-roadmap", headers=hdr, timeout=10).json()
    assert rm["success"] is True and rm["careerTitle"] == "Full Stack Developer" and len(rm["phases"]) >= 4

    wp = requests.get(f"{test_server}/api/work-plans/current", headers=hdr, timeout=10).json()
    assert wp["success"] is True and len(wp["plan"]["days"]) == 30

    ds = requests.get(f"{test_server}/api/student/dashboard-summary", headers=hdr, timeout=10).json()
    assert ds["success"] is True and ds["assessmentsCompleted"] >= 1 and ds["careerTitle"] == "Full Stack Developer"

    # 7. DB check in SQLite
    conn = sqlite3.connect(test_db_path)
    u_row = conn.execute("SELECT Id FROM AspNetUsers WHERE Email = ?", (email,)).fetchone()
    assert u_row is not None
    sp_row = conn.execute("SELECT Id, TargetCareerRoleId FROM StudentProfiles WHERE UserId = ?", (u_row[0],)).fetchone()
    assert sp_row is not None and sp_row[1] == 8
    conn.close()


def test_workflow_2_3_4_6_mentor_student_course_task_skill_verify_and_workspace(test_server, test_db_path):
    """
    Workflows 2, 3, 4 & 6:
    Mentorship request -> Mentor accepts -> Workspace opens -> Chat & Session proposal
    -> Mentor assigns Paid/Freemium/Free course -> Student sees & marks progress
    -> Mentor assigns JavaScript task + updates priority + tries deleting submitted vs unstarted
    -> Student submits evidence -> Mentor approves + verifies JavaScript skill (Level 4/5)
    -> Skill Gap, Readiness, Learning Roadmap, Work Plan, and Notifications reflect changes.
    """
    stu = api_login(test_server, "student@careerai.com", "Student@123")
    men = api_login(test_server, "mentor@careerai.com", "Mentor@123")
    sh = {"Authorization": f"Bearer {stu['token']}"}
    mh = {"Authorization": f"Bearer {men['token']}"}
    ts = int(time.time() * 1000) % 1000000

    # Student sends mentorship request to Mentor Id 1 (Rahul Sharma)
    m_dash0 = requests.get(f"{test_server}/api/mentors/dashboard", headers=mh, timeout=10).json()
    existing_students = m_dash0.get("students", [])
    stu_entry = next((s for s in existing_students if s["email"] == "student@careerai.com"), None)
    if not stu_entry:
        req_r = requests.post(f"{test_server}/api/mentors/request", json={
            "mentorProfileId": 1,
            "reason": "Workflow E2E mentorship",
            "targetCareerTitle": "Full Stack Developer",
            "skillsNeeded": "JavaScript, React",
            "preferredDate": "2026-12-20",
            "preferredTime": "04:00 PM - 05:00 PM",
            "message": f"Request {ts}"
        }, headers=sh, timeout=10)
        assert req_r.status_code == 200
        m_dash = requests.get(f"{test_server}/api/mentors/dashboard", headers=mh, timeout=10).json()
        pend = next(p for p in m_dash["pendingRequests"] if p["studentEmail"] == "student@careerai.com")
        resp = requests.post(f"{test_server}/api/mentors/requests/{pend['id']}/respond", json={
            "action": "accept", "response": "Welcome! Accepted your mentorship."
        }, headers=mh, timeout=10).json()
        assert resp["success"] is True
        m_dash0 = requests.get(f"{test_server}/api/mentors/dashboard", headers=mh, timeout=10).json()
        stu_entry = next(s for s in m_dash0["students"] if s["email"] == "student@careerai.com")

    sid = stu_entry["studentProfileId"]
    conv_id = stu_entry["conversationId"]
    assert conv_id is not None

    # Workflow 6: Workspace chat + Session proposal + Mentor Feedback
    msg_r = requests.post(f"{test_server}/api/workspace/conversations/{conv_id}/messages", json={
        "messageText": f"Hello mentor, working on Day 1 JS tasks {ts}"
    }, headers=sh, timeout=10)
    assert msg_r.status_code == 200
    prop_r = requests.post(f"{test_server}/api/workspace/conversations/{conv_id}/sessions/propose", json={
        "proposedDate": "2026-12-22", "proposedTime": "05:00 PM", "topic": "Code Review", "durationMinutes": 45
    }, headers=mh, timeout=10).json()
    assert prop_r["success"] is True

    fb_r = requests.post(f"{test_server}/api/workspace/conversations/{conv_id}/feedback", json={
        "comments": f"Solid architecture notes {ts}", "improvementSuggestions": "Focus on async edge cases", "rating": 5
    }, headers=mh, timeout=10).json()
    assert fb_r["success"] is True

    # Workflow 2: Mentor assigns a Paid/Freemium React course linked to React skill (Id 7)
    skills = requests.get(f"{test_server}/api/skills", timeout=10).json()
    react_sk = next((s for s in skills if s["name"] == "React"), skills[0])
    js_sk = next((s for s in skills if s["name"] == "JavaScript"), skills[0])

    assign_r = requests.post(f"{test_server}/api/mentors/resources/assign", json={
        "studentProfileId": sid,
        "title": f"Epic React Pro Workshop {ts}",
        "provider": "EpicReact.dev",
        "resourceType": "Course",
        "difficulty": "Intermediate",
        "estimatedHours": 18,
        "url": "https://react.dev/learn",
        "pricingType": "Paid",
        "priceAmount": 1499,
        "priceCurrency": "INR",
        "hasCertificate": True,
        "skillId": react_sk["id"],
        "mentorNote": "Complete modules 1 and 2 before Friday."
    }, headers=mh, timeout=10).json()
    assert assign_r["success"] is True
    rid = assign_r["resourceId"]

    # Student checks Courses -> sees Assigned by Mentor with accurate PAID pricing (NOT free)
    stu_courses = requests.get(f"{test_server}/api/student/recommended-courses", headers=sh, timeout=10).json()
    assigned_hit = next((a for a in stu_courses["assignedByMentor"] if a["resourceId"] == rid), None)
    assert assigned_hit is not None
    assert assigned_hit["pricingType"] == "Paid" and assigned_hit["isFree"] is False and assigned_hit["priceAmount"] == 1499

    # Student marks course Completed -> Mentor sees status sync
    prog_r = requests.post(f"{test_server}/api/student/resources/{rid}/toggle", json={
        "status": "Completed", "progressPercent": 100
    }, headers=sh, timeout=10).json()
    assert prog_r["success"] is True and prog_r["status"] == "Completed"
    m_assigned = requests.get(f"{test_server}/api/mentors/students/{sid}/assigned-resources", headers=mh, timeout=10).json()
    assert any(a["resourceId"] == rid and a["status"] == "Completed" for a in m_assigned["assignments"])

    # Workflow 3: Mentor assigns JavaScript task + unstarted task test
    t_unstarted = requests.post(f"{test_server}/api/mentors/work-plans/add-task", json={
        "studentProfileId": sid, "dayNumber": 1, "title": f"Temp Unstarted {ts}", "requiresSubmission": False
    }, headers=mh, timeout=10).json()
    assert t_unstarted["success"] is True
    del_ok = requests.delete(f"{test_server}/api/mentors/work-plan-tasks/{t_unstarted['taskId']}", headers=mh, timeout=10)
    assert del_ok.status_code == 200

    t_js = requests.post(f"{test_server}/api/mentors/work-plans/add-task", json={
        "studentProfileId": sid,
        "dayNumber": 1,
        "title": f"Build Async JavaScript Task Runner {ts}",
        "description": "Implement Promise queue and REST retry wrapper",
        "priority": "High",
        "taskType": "Project",
        "skillName": "JavaScript",
        "dueDate": "Dec 24, 2026",
        "requiresSubmission": True
    }, headers=mh, timeout=10).json()
    assert t_js["success"] is True
    tid = t_js["taskId"]

    # Mentor updates task deadline/priority cleanly
    upd = requests.put(f"{test_server}/api/mentors/work-plan-tasks/{tid}", json={
        "priority": "High", "dueDate": "Dec 25, 2026"
    }, headers=mh, timeout=10)
    assert upd.status_code == 200

    # Student attempts self-approve -> 403 blocked; submits evidence -> 200
    self_app = requests.post(f"{test_server}/api/work-plan-tasks/{tid}/status", json={"status": "Approved"}, headers=sh, timeout=10)
    assert self_app.status_code == 403
    sub_ev = requests.post(f"{test_server}/api/work-plan-tasks/{tid}/status", json={
        "status": "Submitted", "submissionUrl": f"https://github.com/student/js-runner-{ts}", "submissionNotes": "All unit tests pass."
    }, headers=sh, timeout=10).json()
    assert sub_ev["success"] is True

    # Completed/submitted history cannot be deleted by mentor
    del_block = requests.delete(f"{test_server}/api/mentors/work-plan-tasks/{tid}", headers=mh, timeout=10)
    assert del_block.status_code == 400

    # Workflow 4: Mentor approves task & explicitly verifies JavaScript skill (Level 4/5)
    rev = requests.post(f"{test_server}/api/mentors/work-plan-tasks/{tid}/review", json={
        "decision": "Approve", "feedback": "Clean async handling!"
    }, headers=mh, timeout=10).json()
    assert rev["success"] is True

    ver_sk = requests.post(f"{test_server}/api/mentors/students/{sid}/verify-skill", json={
        "skillId": js_sk["id"], "proficiencyLevel": 4, "note": "Verified on JS Runner submission"
    }, headers=mh, timeout=10).json()
    assert ver_sk["success"] is True and ver_sk["proficiencyLevel"] == 4

    # Verify Skill Gap reflects MentorVerified JavaScript Lv 4/5 & notifications exist for student
    gaps = requests.get(f"{test_server}/api/student/skill-gaps", headers=sh, timeout=10).json()
    js_gap = next((g for g in gaps["gaps"] if g["name"] == "JavaScript"), None)
    if js_gap:
        assert js_gap["currentProficiency"] >= 4 and js_gap["evidenceSource"] == "MentorVerified"

    notifs = requests.get(f"{test_server}/api/notifications", headers=sh, timeout=10).json()
    titles = " | ".join(n["title"] for n in notifs["notifications"])
    assert "Course Assigned" in titles and "Task Approved" in titles and "Skill Verified" in titles


def test_workflow_5_and_7_admin_publishes_career_skill_resource_and_career_switch_consistency(test_server):
    """
    Workflows 5 & 7:
    Admin creates new Skill + new Career (mapped to skills) + Paid & Price-Not-Verified resources.
    Student sees new career, switches target career -> Skill Gap, Readiness, Roadmap, and Work Plan
    recalculate while preserving past AssessmentAttempts.
    """
    adm = api_login(test_server, "admin@careerai.com", "Admin@123")
    stu = api_login(test_server, "student@careerai.com", "Student@123")
    ah = {"Authorization": f"Bearer {adm['token']}"}
    sh = {"Authorization": f"Bearer {stu['token']}"}
    ts = int(time.time() * 1000) % 1000000

    # Admin creates new skill
    sk_r = requests.post(f"{test_server}/api/admin/skills", json={
        "name": f"Kubernetes {ts}", "category": "Technical", "description": "Container orchestration"
    }, headers=ah, timeout=10).json()
    assert sk_r["success"] is True
    sk_id = sk_r["skill"]["id"]

    # Admin creates new career mapped to that skill
    car_r = requests.post(f"{test_server}/api/admin/careers", json={
        "title": f"Platform Engineer {ts}",
        "demandLevel": "Very High",
        "averageSalary": "₹16-32 LPA",
        "description": "Cloud & Kubernetes platform architecture",
        "requiredSkills": [{"skillId": sk_id, "requiredLevel": 80, "priority": "High"}]
    }, headers=ah, timeout=10).json()
    assert car_r["success"] is True
    car_id = car_r["career"]["id"]

    # Admin publishes a Price Not Verified resource mapped to that skill (never auto-marked Free!)
    res_r = requests.post(f"{test_server}/api/admin/resources", json={
        "title": f"CKA Exam Guide {ts}",
        "provider": "Linux Foundation",
        "difficulty": "Advanced",
        "estimatedHours": 25,
        "pricingType": "Price Not Verified",
        "isFree": False,
        "skillId": sk_id,
        "targetCareerRoleId": car_id,
        "url": "https://training.linuxfoundation.org/"
    }, headers=ah, timeout=10).json()
    assert res_r["success"] is True
    assert res_r["resource"]["pricingType"] == "Price Not Verified" and res_r["resource"]["isFree"] is False

    # Student discovers career & switches goal (preserving AssessmentAttempts)
    prof_before = requests.get(f"{test_server}/api/student/profile", headers=sh, timeout=10).json()
    attempts_before = len(prof_before["attempts"])

    careers = requests.get(f"{test_server}/api/jobs", timeout=10).json()
    assert any(c["id"] == car_id for c in careers)

    sw = requests.post(f"{test_server}/api/student/career-goal", json={
        "careerRoleId": car_id, "regenerateWorkPlan": True
    }, headers=sh, timeout=10).json()
    assert sw["success"] is True

    sg = requests.get(f"{test_server}/api/student/skill-gaps", headers=sh, timeout=10).json()
    assert sg["careerTitle"] == f"Platform Engineer {ts}"
    assert any(g["name"] == f"Kubernetes {ts}" for g in sg["gaps"])

    rm = requests.get(f"{test_server}/api/student/learning-roadmap", headers=sh, timeout=10).json()
    assert rm["careerTitle"] == f"Platform Engineer {ts}"

    prof_after = requests.get(f"{test_server}/api/student/profile", headers=sh, timeout=10).json()
    assert len(prof_after["attempts"]) >= attempts_before

    # IDOR / Security check: Student cannot call admin endpoints or mentor skill verification
    assert requests.post(f"{test_server}/api/admin/skills", json={"name": "Hack"}, headers=sh, timeout=10).status_code in (401, 403)
    assert requests.post(f"{test_server}/api/mentors/resources/assign", json={"studentProfileId": 1, "title": "Hack"}, headers=sh, timeout=10).status_code in (401, 403)


def test_workflow_8_combined_resume_assessment_and_goal_day1_reset(test_server):
    ts = int(time.time() * 1000)
    email = f"wf8.{ts}@careerai.test"
    reg = requests.post(f"{test_server}/api/auth/register", json={
        "firstName": "Riya", "lastName": "Verma",
        "email": email, "password": "Password123", "role": "Student"
    }, timeout=10)
    assert reg.status_code == 200
    stu = api_login(test_server, email, "Password123")
    hdr = {"Authorization": f"Bearer {stu['token']}"}

    # 1. Every subject assessment (Id 1..9) has 10 distinct subject-specific questions
    all_tests = requests.get(f"{test_server}/api/assessments", headers=hdr, timeout=10).json()
    assert len(all_tests) >= 9
    seen_first_q = set()
    for t in all_tests[:9]:
        q_resp = requests.get(f"{test_server}/api/assessments/{t['id']}/questions", timeout=10).json()
        qs = q_resp["questions"]
        assert len(qs) == 10, f"Assessment {t['id']} ({t['title']}) expected 10 questions, got {len(qs)}"
        assert all(q["questionType"] == "MCQ" for q in qs), f"Assessment {t['id']} must be MCQ"
        seen_first_q.add(qs[0]["text"])
    assert len(seen_first_q) == 9, "All 9 subjects must have distinct questions"

    # 2. Resume Analyzer directly merges skills into Skill Gap Analyzer
    r_an = requests.post(
        f"{test_server}/api/studentapi/analyze-resume",
        files={"resumeText": (None, "Built Python & SQL backend REST APIs with Git and React projects during internship.")},
        headers=hdr, timeout=10
    )
    assert r_an.status_code == 200 and r_an.json()["success"] is True
    assert r_an.json()["detectedCount"] >= 4

    # 3. Server-graded MCQ submission merges AssessmentScore + ResumeScore into Combined Skill Gap
    q2 = requests.get(f"{test_server}/api/assessments/2/questions", timeout=10).json()["questions"]
    sub = requests.post(f"{test_server}/api/assessments/submit", json={
        "assessmentId": 2,
        "answers": [{"questionId": q["id"], "selectedOptionId": q["options"][0]["id"]} for q in q2]
    }, headers=hdr, timeout=10)
    assert sub.status_code == 200 and sub.json()["success"] is True
    assert sub.json()["totalQuestions"] == 10

    sg_fs = requests.get(f"{test_server}/api/student/skill-gaps?careerId=8", headers=hdr, timeout=10).json()
    sql_row = next(g for g in sg_fs["gaps"] if g["name"] == "SQL")
    assert sql_row["resumeScore"] >= 35
    assert sql_row["assessmentScore"] >= 10
    assert sql_row["currentLevel"] >= sql_row["assessmentScore"]

    # 4. Complete Day 1 tasks & move to Day 2, then switch Career Goal -> auto-resets Work Plan to Day 1
    requests.post(f"{test_server}/api/student/career-goal", json={"careerRoleId": 8}, headers=hdr, timeout=10)
    wp1 = requests.get(f"{test_server}/api/work-plans/current", headers=hdr, timeout=10).json()["plan"]
    assert wp1["currentDay"] == 1
    for t in wp1["days"][0]["tasks"]:
        requests.post(f"{test_server}/api/work-plan-tasks/{t['id']}/status", json={
            "status": "Submitted" if t["requiresSubmission"] else "Approved",
            "submissionUrl": "https://github.com/riya/demo" if t["requiresSubmission"] else None
        }, headers=hdr, timeout=10)
    nxt = requests.post(f"{test_server}/api/work-plans/next-day", json={"carryForwardPending": True}, headers=hdr, timeout=10).json()
    assert nxt["success"] is True and nxt["plan"]["currentDay"] == 2

    # Switch goal to Data Scientist (Id 3) WITHOUT explicit regenerateWorkPlan flag
    sw = requests.post(f"{test_server}/api/student/career-goal", json={"careerRoleId": 3}, headers=hdr, timeout=10).json()
    assert sw["success"] is True and sw["workPlanResetToDay1"] is True and sw["currentDay"] == 1

    wp_new = requests.get(f"{test_server}/api/work-plans/current", headers=hdr, timeout=10).json()["plan"]
    assert wp_new["currentDay"] == 1 and wp_new["overallProgress"] == 0
    assert "Data Scientist" in wp_new["title"]
