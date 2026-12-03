import io
import time
import requests
from conftest import api_login


def test_public_catalog_endpoints_and_404s(test_server):
    assert requests.get(f"{test_server}/api/health", timeout=5).status_code == 200
    r_jobs = requests.get(f"{test_server}/api/jobs", timeout=5)
    assert r_jobs.status_code == 200 and len(r_jobs.json()) >= 8
    assert requests.get(f"{test_server}/api/resources", timeout=5).status_code == 200
    assert requests.get(f"{test_server}/api/assessments", timeout=5).status_code == 200
    assert requests.get(f"{test_server}/api/assessments/999999/questions", timeout=5).status_code == 404


def test_student_profile_resume_career_recommendations_and_chatbot(test_server):
    stu = api_login(test_server, "student@careerai.com", "Student@123")
    h = {"Authorization": f"Bearer {stu['token']}"}

    # Profile GET & PUT validation
    rp = requests.get(f"{test_server}/api/studentapi/profile", headers=h, timeout=10)
    assert rp.status_code == 200 and rp.json()["success"] is True

    bad_cgpa = requests.put(f"{test_server}/api/studentapi/profile", json={"fullName": "Test", "cgpa": 15.0}, headers=h, timeout=10)
    assert bad_cgpa.status_code == 400

    # Resume upload validation: empty, bad extension, corrupt PDF, valid PDF
    r_empty = requests.post(f"{test_server}/api/studentapi/resume", files={"file": ("empty.pdf", b"", "application/pdf")}, headers=h, timeout=10)
    assert r_empty.status_code == 400

    r_exe = requests.post(f"{test_server}/api/studentapi/resume", files={"file": ("evil.exe", b"MZ...", "application/octet-stream")}, headers=h, timeout=10)
    assert r_exe.status_code == 400

    r_corrupt = requests.post(f"{test_server}/api/studentapi/resume", files={"file": ("bad.pdf", b"NOT_A_PDF", "application/pdf")}, headers=h, timeout=10)
    assert r_corrupt.status_code == 400

    valid_pdf = b"%PDF-1.4\n1 0 obj\n<<>>\nendobj\nSkills: C#, Python, SQL, React, Docker\n%%EOF"
    r_ok = requests.post(f"{test_server}/api/studentapi/resume", files={"file": ("resume.pdf", valid_pdf, "application/pdf")}, headers=h, timeout=10)
    assert r_ok.status_code == 200
    res_json = r_ok.json()
    assert res_json["verified"] is False
    assert all(s["verified"] is False for s in res_json["extractedSkills"])

    # Recommendations & Career goal update & Skill gaps
    r_rec = requests.get(f"{test_server}/api/studentapi/recommendations", headers=h, timeout=10)
    assert r_rec.status_code == 200 and len(r_rec.json()["recommendations"]) >= 8

    r_cg = requests.post(f"{test_server}/api/studentapi/career-goal", json={"careerRoleId": 8}, headers=h, timeout=10)
    assert r_cg.status_code == 200 and r_cg.json()["careerTitle"] == "Full Stack Developer"

    r_cg_404 = requests.post(f"{test_server}/api/studentapi/career-goal", json={"careerRoleId": 9999}, headers=h, timeout=10)
    assert r_cg_404.status_code == 404

    # Resource progress toggle
    r_tog = requests.post(f"{test_server}/api/studentapi/resources/1/toggle", json={}, headers=h, timeout=10)
    assert r_tog.status_code == 200 and r_tog.json()["success"] is True

    # Chatbot Bearer auth
    r_bot = requests.post(f"{test_server}/api/chatbot/ask", json={"message": "What are my skill gaps?"}, headers=h, timeout=10)
    assert r_bot.status_code == 200 and "reply" in r_bot.json()


def test_assessment_validation_and_submission(test_server):
    stu = api_login(test_server, "student@careerai.com", "Student@123")
    h = {"Authorization": f"Bearer {stu['token']}"}

    r_qs = requests.get(f"{test_server}/api/assessments/1/questions", timeout=10)
    assert r_qs.status_code == 200
    for q in r_qs.json().get("questions", []):
        for opt in q.get("options", []):
            assert "isCorrect" not in opt

    r_bad = requests.post(f"{test_server}/api/assessments/submit", json={"assessmentId": 1, "correctCount": 5, "totalQuestions": 10, "percentageScore": 150}, headers=h, timeout=10)
    assert r_bad.status_code == 400

    r_404 = requests.post(f"{test_server}/api/assessments/submit", json={"assessmentId": 99999, "correctCount": 5, "totalQuestions": 10, "percentageScore": 50}, headers=h, timeout=10)
    assert r_404.status_code == 404

    r_good = requests.post(f"{test_server}/api/assessments/submit", json={"assessmentId": 1, "correctCount": 9, "totalQuestions": 10, "percentageScore": 90}, headers=h, timeout=10)
    assert r_good.status_code == 200 and r_good.json()["percentageScore"] == 90


def test_razorpay_test_mode_order_and_booking(test_server):
    stu = api_login(test_server, "student@careerai.com", "Student@123")
    h = {"Authorization": f"Bearer {stu['token']}"}

    r_cfg = requests.get(f"{test_server}/api/payments/config", timeout=10)
    assert r_cfg.status_code == 200 and r_cfg.json()["currency"] == "INR"

    mentors = requests.get(f"{test_server}/api/mentors", timeout=10).json()
    target_m = next(m for m in mentors if m["email"] != "mentor@careerai.com")

    r_ord = requests.post(
        f"{test_server}/api/payments/create-order",
        json={"mentorProfileId": target_m["id"], "sessionType": "Resume Review (30 min)", "preferredDate": "2027-02-01", "preferredTime": "04:00 PM"},
        headers=h,
        timeout=10,
    )
    assert r_ord.status_code == 200
    order_id = r_ord.json()["orderId"]

    r_ver = requests.post(
        f"{test_server}/api/payments/verify-and-book",
        json={"orderId": order_id, "razorpayPaymentId": "pay_test_autotest1", "razorpaySignature": "sig_test_verified", "paymentMethod": "UPI", "message": "Resume check"},
        headers=h,
        timeout=10,
    )
    assert r_ver.status_code == 200 and r_ver.json()["amountInr"] == 299
