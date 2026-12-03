"""
Inject clean, pristine topbar profile dropdown into all 12 authenticated pages
"""
import os, re

DIR = r"C:\Users\anshi\Desktop\c#\CareerAI\frontend"

CLEAN_PROFILE_WRAP = '''<div class="profile-dropdown-wrap">
        <button class="profile-btn" onclick="document.getElementById('profileMenu').classList.toggle('open')">
          <div class="avatar" id="navAvatar">?</div>
          <div>
            <div class="profile-btn-name" id="navName">Loading...</div>
            <div class="profile-btn-role role-student" id="navRoleBadge">Role</div>
          </div>
          <i class="fas fa-chevron-down" style="font-size:0.65rem;color:var(--grey);margin-left:4px"></i>
        </button>
        <div class="dropdown-menu" id="profileMenu">
          <div class="dropdown-head">
            <strong id="dropName">User</strong>
            <small id="dropEmail">user@careerai.com</small>
          </div>
          <div id="dropRoleLinks"></div>
          <div class="dropdown-divider"></div>
          <a href="login.html" class="dropdown-link danger" onclick="api.logout()"><i class="fas fa-sign-out-alt"></i> Sign Out</a>
        </div>
      </div>'''

# Specific buttons or controls that belong before the profile dropdown on each page
PAGE_CONTROLS = {
    "dashboard.html": '<a href="assessments.html" class="btn btn-green btn-sm"><i class="fas fa-play"></i> Take Assessment</a>',
    "assessments.html": '',
    "take-test.html": '<div style="display:flex;align-items:center;gap:0.5rem;background:var(--bg);border:1px solid var(--border);border-radius:var(--radius-sm);padding:0.3rem 0.75rem"><i class="fas fa-clock" style="color:var(--green)"></i><span id="timer" style="font-size:1rem;font-weight:700;color:var(--navy);font-variant-numeric:tabular-nums">45:00</span></div><button class="btn btn-danger btn-sm" onclick="submitTest()"><i class="fas fa-paper-plane"></i> Submit</button>',
    "skill-gap.html": '<select class="form-select" style="width:200px" onchange="changeRole(this.value)" id="roleSelect"><option value="fullstack">Full Stack Developer</option><option value="data">Data Scientist</option><option value="devops">DevOps Engineer</option><option value="pm">Product Manager</option><option value="design">UI/UX Designer</option></select><button class="btn btn-outline btn-sm" onclick="downloadReport()"><i class="fas fa-download"></i> Report</button>',
    "resources.html": '<input type="search" class="form-control" placeholder="Search courses..." style="width:200px" oninput="searchCourses(this.value)">',
    "learning-path.html": '<button class="btn btn-outline btn-sm" onclick="api.showToast(\'Roadmap exported as PDF!\',\'success\')"><i class="fas fa-download"></i> Export PDF</button>',
    "mentors.html": '<input type="search" class="form-control" placeholder="Search mentors..." style="width:200px" oninput="searchMentors(this.value)">',
    "career-goal.html": '',
    "profile.html": '<button class="btn btn-outline btn-sm" onclick="api.showToast(\'Profile exported as PDF!\',\'success\')"><i class="fas fa-download"></i> Export</button>',
    "admin.html": '<button class="btn btn-green btn-sm" onclick="api.showToast(\'System report generated!\',\'success\')"><i class="fas fa-file-alt"></i> Export Report</button>',
    "mentor-dashboard.html": '<button class="btn btn-green btn-sm" onclick="showMentorSection(\'requests\')"><i class="fas fa-inbox"></i> View Requests</button>',
    "counsellor.html": '<button class="btn btn-outline btn-sm" onclick="api.showToast(\'Oversight report downloaded!\',\'success\')"><i class="fas fa-download"></i> Export</button>'
}

for fname, controls in PAGE_CONTROLS.items():
    fpath = os.path.join(DIR, fname)
    if not os.path.exists(fpath):
        continue
    
    with open(fpath, 'r', encoding='utf-8') as f:
        content = f.read()

    # Match the <header class="topbar">...</header>
    topbar_pattern = re.compile(r'(<header class="topbar">.*?<div class="topbar-right">)(.*?)(</div>\s*</header>)', re.DOTALL)
    m = topbar_pattern.search(content)
    if m:
        prefix = m.group(1)
        suffix = m.group(3)
        controls_block = f"\n      {controls}" if controls else ""
        new_body = f"{controls_block}\n      {CLEAN_PROFILE_WRAP}\n    "
        content = content[:m.start()] + prefix + new_body + suffix + content[m.end():]
        with open(fpath, 'w', encoding='utf-8') as f:
            f.write(content)
        print(f"Fixed {fname}")
    else:
        print(f"Could not match topbar in {fname}")

print("\nAll topbars perfectly rebuilt.")
