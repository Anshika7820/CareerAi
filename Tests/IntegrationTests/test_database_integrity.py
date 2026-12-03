import sqlite3
import time
import requests
from conftest import api_login


REQUIRED_TABLES = [
    "AspNetUsers", "AspNetRoles", "AspNetUserRoles",
    "StudentProfiles", "MentorProfiles", "CareerRoles", "Skills",
    "CareerSkillRequirements", "Assessments", "Questions", "QuestionOptions",
    "AssessmentAttempts", "StudentSkillScores", "SkillGaps",
    "LearningResources", "ResourceSkillMappings", "StudentResourceProgress",
    "MentorshipRequests", "MentorSessions", "Notifications", "PaymentTransactions",
    "WorkPlans", "WorkPlanDays", "WorkPlanTasks", "WorkPlanTemplates",
    "MentorshipConversations", "ChatMessages", "SessionProposals",
    "MentorFeedbacks", "Announcements", "AuditLogs",
]


def test_all_database_tables_and_indexes_exist(test_server, test_db_path):
    conn = sqlite3.connect(test_db_path)
    cur = conn.cursor()
    tables = {r[0] for r in cur.execute("SELECT name FROM sqlite_master WHERE type='table'")}
    missing = [t for t in REQUIRED_TABLES if t not in tables]
    assert not missing, f"Missing DB tables: {missing}"

    indexes = {r[0] for r in cur.execute("SELECT name FROM sqlite_master WHERE type='index'")}
    assert any("Notifications" in i for i in indexes)
    assert any("ChatMessages" in i for i in indexes)
    conn.close()


def test_data_persists_across_sessions_and_deactivation_preserves_history(test_server, test_db_path):
    ts = int(time.time() * 1000)
    email = f"dbpersist.{ts}@student.edu"
    requests.post(
        f"{test_server}/api/auth/register",
        json={"firstName": "Persist", "lastName": "Tester", "email": email, "password": "Password1", "role": "Student"},
        timeout=10,
    ).raise_for_status()

    u = api_login(test_server, email, "Password1")
    h = {"Authorization": f"Bearer {u['token']}"}

    # Update profile
    r_upd = requests.put(
        f"{test_server}/api/studentapi/profile",
        json={"fullName": "Persist Tester Updated", "university": "IIT Madras", "cgpa": 9.1},
        headers=h,
        timeout=10,
    )
    assert r_upd.status_code == 200

    # Re-login and confirm DB persistence
    u2 = api_login(test_server, email, "Password1")
    r_prof = requests.get(f"{test_server}/api/studentapi/profile", headers={"Authorization": f"Bearer {u2['token']}"}, timeout=10)
    assert r_prof.status_code == 200
    assert r_prof.json()["profile"]["university"] == "IIT Madras"

    # Admin suspends user -> audit/profile history remains intact in DB
    adm = api_login(test_server, "admin@careerai.com", "Admin@123")
    r_tog = requests.post(
        f"{test_server}/api/admin/users/{u2['id']}/toggle",
        headers={"Authorization": f"Bearer {adm['token']}"},
        timeout=10,
    )
    assert r_tog.status_code == 200 and r_tog.json()["status"] == "Suspended"

    conn = sqlite3.connect(test_db_path)
    row = conn.execute("SELECT FullName, IsActive FROM AspNetUsers WHERE Email = ?", (email,)).fetchone()
    assert row is not None and row[0] == "Persist Tester Updated" and row[1] == 0
    prof_row = conn.execute("SELECT University FROM StudentProfiles WHERE UserId = ?", (u2["id"],)).fetchone()
    assert prof_row is not None and prof_row[0] == "IIT Madras"
    conn.close()
