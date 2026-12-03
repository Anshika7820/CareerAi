import time
import concurrent.futures
import requests
from conftest import api_login


def test_full_cross_portal_e2e_journey_and_performance(test_server):
    ts = int(time.time() * 1000)
    stu_email = f"e2estu.{ts}@student.edu"
    men = api_login(test_server, "mentor@careerai.com", "Mentor@123")
    adm = api_login(test_server, "admin@careerai.com", "Admin@123")
    mh = {"Authorization": f"Bearer {men['token']}"}
    ah = {"Authorization": f"Bearer {adm['token']}"}

    # Test A: Register -> Login -> Profile -> Career Goal -> Assessment -> WorkPlan
    r_reg = requests.post(
        f"{test_server}/api/auth/register",
        json={"firstName": "E2E", "lastName": "Journey", "email": stu_email, "password": "Password1", "role": "Student", "institution": "BITS Pilani"},
        timeout=10,
    )
    assert r_reg.status_code == 200
    stu = api_login(test_server, stu_email, "Password1")
    sh = {"Authorization": f"Bearer {stu['token']}"}

    t0 = time.time()
    r_wp = requests.get(f"{test_server}/api/work-plans/current", headers=sh, timeout=10)
    elapsed_ms = (time.time() - t0) * 1000
    assert r_wp.status_code == 200 and elapsed_ms < 4000, f"WorkPlan took {elapsed_ms:.0f}ms"
    assert requests.post(f"{test_server}/api/studentapi/career-goal", json={"careerRoleId": 8}, headers=sh, timeout=10).status_code == 200
    assert requests.post(f"{test_server}/api/assessments/submit", json={"assessmentId": 1, "correctCount": 8, "totalQuestions": 10, "percentageScore": 80}, headers=sh, timeout=10).status_code == 200

    # Test B: Mentorship request -> Duplicate guard -> Mentor Accept -> Workspace -> Messages -> Session -> Feedback
    mentors = requests.get(f"{test_server}/api/mentors", timeout=10).json()
    rahul_m = next(m for m in mentors if m["email"] == "mentor@careerai.com")

    r_mreq = requests.post(
        f"{test_server}/api/mentors/request",
        json={"mentorProfileId": rahul_m["id"], "reason": "Full Stack Career Plan", "targetCareerTitle": "Full Stack Developer", "preferredDate": "2027-04-12", "preferredTime": "05:00 PM"},
        headers=sh,
        timeout=10,
    )
    assert r_mreq.status_code == 200
    req_id = r_mreq.json()["requestId"]

    # Duplicate blocked
    assert requests.post(f"{test_server}/api/mentors/request", json={"mentorProfileId": rahul_m["id"], "reason": "Dup"}, headers=sh, timeout=10).status_code == 400

    # Mentor sees pending request & accepts
    mdash = requests.get(f"{test_server}/api/mentors/dashboard", headers=mh, timeout=10).json()
    assert any(p["id"] == req_id for p in mdash["pendingRequests"])
    r_acc = requests.post(f"{test_server}/api/mentors/requests/{req_id}/respond", json={"action": "accept", "response": "Welcome!"}, headers=mh, timeout=10)
    assert r_acc.status_code == 200 and r_acc.json().get("conversationId")
    conv_id = r_acc.json()["conversationId"]

    # Concurrent chat messages + read receipt
    def send_msg(i):
        return requests.post(
            f"{test_server}/api/workspace/conversations/{conv_id}/messages",
            json={"messageText": f"Concurrent message #{i}"},
            headers=sh,
            timeout=10,
        ).status_code

    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
        statuses = list(pool.map(send_msg, range(4)))
    assert all(s == 200 for s in statuses), statuses

    assert requests.post(f"{test_server}/api/workspace/conversations/{conv_id}/messages/read", headers=mh, timeout=10).status_code == 200

    # Session proposal -> Confirm -> Complete -> Feedback + task
    r_prop = requests.post(
        f"{test_server}/api/workspace/conversations/{conv_id}/sessions/propose",
        json={"proposedDate": "2027-05-20", "proposedTime": "03:00 PM", "topic": "E2E Review"},
        headers=sh,
        timeout=10,
    )
    assert r_prop.status_code == 200
    prop_id = r_prop.json()["proposal"]["id"]

    r_conf = requests.post(f"{test_server}/api/workspace/proposals/{prop_id}/respond", json={"decision": "Confirm"}, headers=mh, timeout=10)
    assert r_conf.status_code == 200
    sess_id = r_conf.json()["session"]["id"]

    assert requests.post(f"{test_server}/api/workspace/sessions/{sess_id}/complete", json={"notes": "Great session"}, headers=mh, timeout=10).status_code == 200
    r_fb = requests.post(
        f"{test_server}/api/workspace/conversations/{conv_id}/feedback",
        json={"comments": "Strong progress", "improvementSuggestions": "Focus on System Design", "rating": 5, "nextActionTaskTitle": "E2E System Design Task"},
        headers=mh,
        timeout=10,
    )
    assert r_fb.status_code == 200

    # Test C: Student submits newly added task -> Mentor requests revision -> Student resubmits -> Mentor approves
    wp2 = requests.get(f"{test_server}/api/work-plans/current", headers=sh, timeout=10).json()["plan"]
    assigned = next(t for t in wp2["days"][0]["tasks"] if t["title"] == "E2E System Design Task")

    assert requests.post(f"{test_server}/api/work-plan-tasks/{assigned['id']}/status", json={"status": "Submitted", "submissionUrl": "https://github.com/test/repo"}, headers=sh, timeout=10).status_code == 200
    assert requests.post(f"{test_server}/api/mentors/work-plan-tasks/{assigned['id']}/review", json={"decision": "Needs Revision", "feedback": "Add tests"}, headers=mh, timeout=10).status_code == 200
    assert requests.post(f"{test_server}/api/work-plan-tasks/{assigned['id']}/status", json={"status": "Submitted", "submissionUrl": "https://github.com/test/repo-v2"}, headers=sh, timeout=10).status_code == 200
    assert requests.post(f"{test_server}/api/mentors/work-plan-tasks/{assigned['id']}/review", json={"decision": "Approve", "feedback": "Looks great!"}, headers=mh, timeout=10).status_code == 200

    # Test D: Admin broadcast & catalog updates -> Student sees notifications
    assert requests.post(f"{test_server}/api/admin/careers", json={"title": f"QA Architect {ts}", "demandLevel": "High", "averageSalary": "₹12-26 LPA"}, headers=ah, timeout=10).status_code == 200
    assert requests.post(f"{test_server}/api/admin/assessments", json={"title": f"QA Automation Check {ts}", "category": "Technical"}, headers=ah, timeout=10).status_code == 200
    assert requests.post(f"{test_server}/api/admin/resources", json={"title": f"Playwright Guide {ts}", "provider": "Microsoft"}, headers=ah, timeout=10).status_code == 200
    assert requests.post(f"{test_server}/api/admin/announcements", json={"title": f"Notice {ts}", "audience": "Students Only", "body": "Updated catalog live."}, headers=ah, timeout=10).status_code == 200

    stu_notifs = requests.get(f"{test_server}/api/notifications", headers=sh, timeout=10).json()["notifications"]
    titles = " | ".join(n["title"] for n in stu_notifs)
    assert "Feedback" in titles and "Approved" in titles and f"Notice {ts}" in titles
