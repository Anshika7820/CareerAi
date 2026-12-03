import time
import requests
from conftest import api_login


def test_swagger_openapi_spec_available(test_server):
    r = requests.get(f"{test_server}/swagger/v1/swagger.json", timeout=10)
    assert r.status_code == 200, r.text
    spec = r.json()
    paths = {k.lower() for k in spec.get("paths", {}).keys()}
    assert "/api/auth/login" in paths
    assert "/api/studentapi/profile" in paths
    assert "/api/work-plans/current" in paths
    assert "/api/workspace/conversations" in paths
    assert "/api/admin/overview" in paths


def test_strictly_three_roles_enforced(test_server):
    admin = api_login(test_server, "admin@careerai.com", "Admin@123")
    r = requests.get(
        f"{test_server}/api/admin/overview",
        headers={"Authorization": f"Bearer {admin['token']}"},
        timeout=10,
    )
    assert r.status_code == 200
    roles = {u["role"] for u in r.json()["users"]}
    assert roles.issubset({"Student", "Mentor", "Admin"}), f"Unexpected roles found: {roles}"
    assert "Student" in roles and "Mentor" in roles and "Admin" in roles


def test_password_policy_accepts_numeric_and_rejects_short_or_no_digit(test_server):
    ts = int(time.time() * 1000)
    # Valid 6+ chars with digit (no lowercase needed)
    r_ok = requests.post(
        f"{test_server}/api/auth/register",
        json={"firstName": "Num", "lastName": "Pass", "email": f"num.{ts}@test.edu", "password": "123456", "role": "Student"},
        timeout=10,
    )
    assert r_ok.status_code == 200, r_ok.text

    # Invalid: no digit
    r_nodigit = requests.post(
        f"{test_server}/api/auth/register",
        json={"firstName": "No", "lastName": "Digit", "email": f"nodig.{ts}@test.edu", "password": "abcdef", "role": "Student"},
        timeout=10,
    )
    assert r_nodigit.status_code == 400

    # Invalid: too short (< 6 chars)
    r_short = requests.post(
        f"{test_server}/api/auth/register",
        json={"firstName": "Short", "lastName": "Pwd", "email": f"short.{ts}@test.edu", "password": "ab1", "role": "Student"},
        timeout=10,
    )
    assert r_short.status_code == 400


def test_skill_gap_readiness_math_consistency(test_server):
    stu = api_login(test_server, "student@careerai.com", "Student@123")
    r = requests.get(
        f"{test_server}/api/studentapi/skill-gaps",
        headers={"Authorization": f"Bearer {stu['token']}"},
        timeout=10,
    )
    assert r.status_code == 200
    body = r.json()
    assert 0 <= body["readinessScore"] <= 100
    for g in body["gaps"]:
        expected_gap = max(0, g["requiredLevel"] - g["currentLevel"])
        assert g["gapSize"] == expected_gap, f"Math mismatch on {g}"
