import time
import requests
from conftest import api_login


def test_unauthenticated_requests_rejected_401(test_server):
    protected_gets = [
        "/api/studentapi/profile",
        "/api/studentapi/skill-gaps",
        "/api/studentapi/readiness",
        "/api/work-plans/current",
        "/api/workspace/conversations",
        "/api/notifications",
        "/api/mentors/dashboard",
        "/api/mentors/work-plans",
        "/api/admin/overview",
    ]
    for path in protected_gets:
        r = requests.get(f"{test_server}{path}", timeout=5)
        assert r.status_code == 401, f"{path} returned {r.status_code} instead of 401"

    assert requests.post(f"{test_server}/api/chatbot/ask", json={"message": "hi"}, timeout=5).status_code == 401
    assert requests.post(f"{test_server}/hubs/notifications/negotiate?negotiateVersion=1", timeout=5).status_code in (401, 400)


def test_role_escalation_and_cross_role_access_blocked(test_server):
    ts = int(time.time() * 1000)
    # Trying to register as "Admin" must be ignored and forced to Student
    r_reg = requests.post(
        f"{test_server}/api/auth/register",
        json={"firstName": "Esc", "lastName": "Tester", "email": f"esc.{ts}@test.edu", "password": "Password1", "role": "Admin"},
        timeout=10,
    )
    assert r_reg.status_code == 200
    assert r_reg.json()["user"]["role"] == "Student"

    stu = api_login(test_server, f"esc.{ts}@test.edu", "Password1")
    sh = {"Authorization": f"Bearer {stu['token']}"}
    assert requests.get(f"{test_server}/api/admin/overview", headers=sh, timeout=5).status_code == 401
    assert requests.get(f"{test_server}/api/mentors/dashboard", headers=sh, timeout=5).status_code == 401
    assert requests.post(f"{test_server}/api/admin/users", json={"fullName": "x", "email": "x@x.com", "password": "Password1"}, headers=sh, timeout=5).status_code == 401

    men = api_login(test_server, "mentor@careerai.com", "Mentor@123")
    mh = {"Authorization": f"Bearer {men['token']}"}
    assert requests.get(f"{test_server}/api/admin/overview", headers=mh, timeout=5).status_code == 401
    assert requests.post(f"{test_server}/api/admin/announcements", json={"title": "x", "body": "y"}, headers=mh, timeout=5).status_code == 401


def test_idor_isolation_between_students_mentors_conversations_and_notifications(test_server):
    stu_main = api_login(test_server, "student@careerai.com", "Student@123")
    stu_other = api_login(test_server, "sneha.reddy@student.edu", "Student@123")
    men = api_login(test_server, "mentor@careerai.com", "Mentor@123")
    adm = api_login(test_server, "admin@careerai.com", "Admin@123")

    h_main = {"Authorization": f"Bearer {stu_main['token']}"}
    h_other = {"Authorization": f"Bearer {stu_other['token']}"}
    h_men = {"Authorization": f"Bearer {men['token']}"}
    h_adm = {"Authorization": f"Bearer {adm['token']}"}

    # 1. Student work plan IDOR: sneha cannot update Anshika's task
    wp = requests.get(f"{test_server}/api/work-plans/current", headers=h_main, timeout=10).json()["plan"]
    sub_task = next(t for d in wp["days"] for t in d["tasks"] if t["requiresSubmission"])
    self_task = next(t for d in wp["days"] for t in d["tasks"] if not t["requiresSubmission"])

    r_idor_task = requests.post(f"{test_server}/api/work-plan-tasks/{self_task['id']}/status", json={"status": "Approved"}, headers=h_other, timeout=10)
    assert r_idor_task.status_code == 403

    # 2. Student cannot directly approve a submission-required task
    r_self_approve = requests.post(f"{test_server}/api/work-plan-tasks/{sub_task['id']}/status", json={"status": "Approved"}, headers=h_main, timeout=10)
    assert r_self_approve.status_code == 403

    # 3. Mentor cannot inspect or add tasks to unassigned student (sneha.reddy)
    m_wps = requests.get(f"{test_server}/api/mentors/work-plans", headers=h_men, timeout=10).json()["students"]
    assert all(s["studentEmail"] != "sneha.reddy@student.edu" for s in m_wps)

    # Find sneha's StudentProfileId from DB lookup via Admin not needed: test IDOR against profile ID outside mentor's authorized set
    sneha_plan = requests.get(f"{test_server}/api/work-plans/current", headers=h_other, timeout=10).json()["plan"]
    sneha_task_id = sneha_plan["days"][0]["tasks"][0]["id"]
    r_men_unauth_rev = requests.post(
        f"{test_server}/api/mentors/work-plan-tasks/{sneha_task_id}/review",
        json={"decision": "Approve", "feedback": "IDOR attempt"},
        headers=h_men,
        timeout=10,
    )
    assert r_men_unauth_rev.status_code == 403

    # 4. Private conversation IDOR: sneha & Admin cannot view Anshika <-> Rahul conversation
    convs = requests.get(f"{test_server}/api/workspace/conversations", headers=h_main, timeout=10).json()["conversations"]
    conv_id = convs[0]["id"]
    assert requests.get(f"{test_server}/api/workspace/conversations/{conv_id}", headers=h_other, timeout=10).status_code == 403
    assert requests.get(f"{test_server}/api/workspace/conversations/{conv_id}", headers=h_adm, timeout=10).status_code == 403

    # 5. Notification privacy: sneha cannot delete Anshika's notification
    main_notifs = requests.get(f"{test_server}/api/notifications", headers=h_main, timeout=10).json()["notifications"]
    if main_notifs:
        r_del = requests.delete(f"{test_server}/api/notifications/{main_notifs[0]['id']}", headers=h_other, timeout=10)
        assert r_del.status_code == 404


def test_sqli_login_rejected_and_no_stack_trace_leakage(test_server):
    r_sqli = requests.post(
        f"{test_server}/api/auth/login",
        json={"email": "' OR '1'='1' --", "password": "' OR '1'='1"},
        timeout=10,
    )
    assert r_sqli.status_code == 401
    assert "System." not in r_sqli.text and "SqliteException" not in r_sqli.text
