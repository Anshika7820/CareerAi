import time
from playwright.sync_api import sync_playwright
from conftest import FRONTEND_URL


PUBLIC_PAGES = ["index.html", "login.html", "register.html"]
STUDENT_PAGES = [
    "dashboard.html", "work-plan.html", "profile.html", "career-goal.html",
    "assessments.html", "take-test.html", "skill-gap.html", "learning-path.html",
    "resources.html", "mentors.html", "mentorship-workspace.html",
]
MENTOR_PAGES = ["mentor-dashboard.html", "counsellor.html", "mentorship-workspace.html"]
ADMIN_PAGES = ["admin.html"]


def _attach_error_collectors(page):
    js_errors = []
    console_errors = []
    page.on("pageerror", lambda err: js_errors.append(str(err)))
    page.on("console", lambda msg: console_errors.append(msg.text) if msg.type == "error" else None)
    return js_errors, console_errors


def test_public_pages_and_auth_redirect_guard():
    with sync_playwright() as p:
        browser = p.chromium.launch(headless=True)
        ctx = browser.new_context(viewport={"width": 1440, "height": 900})
        page = ctx.new_page()
        js_errors, _ = _attach_error_collectors(page)

        for pg in PUBLIC_PAGES:
            page.goto(f"{FRONTEND_URL}/{pg}", wait_until="networkidle")
            assert len(page.inner_text("body").strip()) > 50, f"Blank page {pg}"

        # Unauthenticated direct URL access to protected page redirects to login.html
        page.goto(f"{FRONTEND_URL}/admin.html", wait_until="networkidle")
        assert "login.html" in page.url, f"Unauthenticated user was not redirected: {page.url}"
        assert not js_errors, f"Uncaught JS errors on public/redirect: {js_errors}"
        browser.close()


def test_student_portal_ui_all_pages_and_responsive_viewports():
    with sync_playwright() as p:
        browser = p.chromium.launch(headless=True)
        ctx = browser.new_context(viewport={"width": 1440, "height": 900})
        page = ctx.new_page()
        js_errors, _ = _attach_error_collectors(page)

        # Sign in via real login form
        page.goto(f"{FRONTEND_URL}/login.html", wait_until="networkidle")
        page.fill("#emailInput", "student@careerai.com")
        page.fill("#passwordInput", "Student@123")
        page.click("#submitBtn")
        page.wait_for_url("**/dashboard.html", timeout=10000)
        page.wait_for_load_state("networkidle")

        # Role enforcement: Student visiting admin.html or mentor-dashboard.html is redirected back
        page.goto(f"{FRONTEND_URL}/admin.html", wait_until="networkidle")
        assert "dashboard.html" in page.url, f"Student stayed on admin.html: {page.url}"

        # Visit every Student portal page at desktop width
        for pg in STUDENT_PAGES:
            page.goto(f"{FRONTEND_URL}/{pg}", wait_until="networkidle")
            assert pg in page.url, f"Unexpected redirect from {pg} -> {page.url}"
            assert page.locator("#notifWrap").count() == 1, f"Missing notification bell on {pg}"

        # Test Notification Centre modal opens on dashboard
        page.goto(f"{FRONTEND_URL}/dashboard.html", wait_until="networkidle")
        page.click("button[aria-label='Notifications']")
        page.click("text=Centre")
        assert page.locator("#notifCentreModal").is_visible()

        # Responsive checks: Tablet (768x1024) & Mobile (375x812)
        for vp in [{"width": 768, "height": 1024}, {"width": 375, "height": 812}]:
            page.set_viewport_size(vp)
            page.goto(f"{FRONTEND_URL}/work-plan.html", wait_until="networkidle")
            assert len(page.inner_text("body").strip()) > 50

        assert not js_errors, f"Uncaught JS errors in Student portal: {js_errors}"
        browser.close()


def test_mentor_and_admin_portals_and_live_user_creation_ui():
    ts = int(time.time())
    with sync_playwright() as p:
        browser = p.chromium.launch(headless=True)

        # 1. Mentor Login & Portal Audit
        m_ctx = browser.new_context(viewport={"width": 1440, "height": 900})
        m_page = m_ctx.new_page()
        m_errors, _ = _attach_error_collectors(m_page)
        m_page.goto(f"{FRONTEND_URL}/login.html", wait_until="networkidle")
        m_page.fill("#emailInput", "mentor@careerai.com")
        m_page.fill("#passwordInput", "Mentor@123")
        m_page.click("#submitBtn")
        m_page.wait_for_url("**/mentor-dashboard.html", timeout=10000)

        for pg in MENTOR_PAGES:
            m_page.goto(f"{FRONTEND_URL}/{pg}", wait_until="networkidle")
            assert pg in m_page.url
            assert m_page.locator("#notifWrap").count() == 1

        # Mentor cannot access admin.html
        m_page.goto(f"{FRONTEND_URL}/admin.html", wait_until="networkidle")
        assert "mentor-dashboard.html" in m_page.url
        assert not m_errors, f"Mentor JS errors: {m_errors}"
        m_ctx.close()

        # 2. Admin Login & UI Account Creation Reflection
        a_ctx = browser.new_context(viewport={"width": 1440, "height": 900})
        a_page = a_ctx.new_page()
        a_errors, _ = _attach_error_collectors(a_page)
        a_page.goto(f"{FRONTEND_URL}/login.html", wait_until="networkidle")
        a_page.fill("#emailInput", "admin@careerai.com")
        a_page.fill("#passwordInput", "Admin@123")
        a_page.click("#submitBtn")
        a_page.wait_for_url("**/admin.html", timeout=10000)
        a_page.wait_for_load_state("networkidle")

        # Add Mentor via Modal
        a_page.click("button:has-text('Add Mentor')")
        a_page.fill("#auName", f"Playwright Mentor {ts}")
        a_page.fill("#auEmail", f"pwmentor.{ts}@career.edu")
        a_page.fill("#auPassword", "123456")
        a_page.fill("#auCompany", "OpenAI")
        a_page.fill("#auJobTitle", "Staff Mentor")
        a_page.click("#auSubmitBtn")
        a_page.wait_for_timeout(1500)
        assert f"Playwright Mentor {ts}" in a_page.inner_text("#usersTable")
        assert f"Playwright Mentor {ts}" in a_page.inner_text("#approvedMentorsTable")

        assert not a_errors, f"Admin JS errors: {a_errors}"
        a_ctx.close()
        browser.close()

        # Clean up temporary Playwright-created mentor so live Find Mentors stays tidy
        import os, sqlite3
        db_path = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "backend", "careerai.db"))
        if os.path.exists(db_path):
            conn = sqlite3.connect(db_path)
            email = f"pwmentor.{ts}@career.edu"
            row = conn.execute("SELECT Id FROM AspNetUsers WHERE Email = ?", (email,)).fetchone()
            if row:
                uid = row[0]
                conn.execute("DELETE FROM Notifications WHERE UserId = ? OR SenderUserId = ?", (uid, uid))
                conn.execute("DELETE FROM AuditLogs WHERE UserId = ?", (uid,))
                conn.execute("DELETE FROM MentorProfiles WHERE UserId = ?", (uid,))
                conn.execute("DELETE FROM AspNetUserRoles WHERE UserId = ?", (uid,))
                conn.execute("DELETE FROM AspNetUsers WHERE Id = ?", (uid,))
                conn.commit()
            conn.close()
