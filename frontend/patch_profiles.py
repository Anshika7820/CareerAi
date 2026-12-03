"""
Patch all authenticated CareerPath pages to use universal profile dropdown
with role-aware dynamic content via api.initProfile()
"""
import re, os

DIR = r"C:\Users\anshi\Desktop\c#\CareerAI\frontend"

PAGES = [
    "dashboard.html","assessments.html","take-test.html","skill-gap.html",
    "resources.html","learning-path.html","mentors.html","career-goal.html",
    "profile.html","admin.html","mentor-dashboard.html","counsellor.html"
]

# Universal profile-dropdown-wrap HTML to inject
UNIVERSAL_DROPDOWN = '''<div class="profile-dropdown-wrap">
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

# Script block to add before </body> if not already using initProfile
INIT_SCRIPT = '''
<script>
// Auto-init role-aware profile on every authenticated page
document.addEventListener('DOMContentLoaded', function() {
  api.initProfile();
  // close dropdown on outside click
  document.addEventListener('click', function(e) {
    if (!e.target.closest('.profile-dropdown-wrap')) {
      document.getElementById('profileMenu')?.classList.remove('open');
    }
  });
});
</script>
'''

patched = 0
for page in PAGES:
    path = os.path.join(DIR, page)
    if not os.path.exists(path):
        print(f"MISSING: {page}")
        continue

    with open(path, 'r', encoding='utf-8') as f:
        content = f.read()

    original = content

    # Replace entire .profile-dropdown-wrap block (old hardcoded version)
    # Pattern: from <div class="profile-dropdown-wrap"> to its closing </div>
    # Use a simple greedy approach
    pattern = r'<div class="profile-dropdown-wrap">.*?</div>\s*</div>'
    
    if re.search(pattern, content, re.DOTALL):
        content = re.sub(pattern, UNIVERSAL_DROPDOWN, content, count=1, flags=re.DOTALL)
        print(f"  PATCHED dropdown: {page}")
    else:
        print(f"  NO dropdown wrap found: {page}")

    # Remove old inline toggleDropdown/initProfile scripts that are now handled globally
    # Remove toggleDropdown function if present
    content = re.sub(r'function toggleDropdown\(\)\{.*?\}\n', '', content, flags=re.DOTALL)
    content = re.sub(r'function toggleDropdown\(\) \{.*?\}\n', '', content, flags=re.DOTALL)
    
    # Remove old user init blocks (const user=api.getUser(); ... navAvatar etc.)
    # These 5-line blocks that set navAvatar, navName etc.
    content = re.sub(
        r'const user=api\.getUser\(\);\nif\(user\)\{.*?document\.getElementById\(\'dropEmail\'\)\.textContent=user\.email\|\|\'\';\n\}',
        '',
        content,
        flags=re.DOTALL
    )
    
    # Remove old window.addEventListener click for dropdown if already handled
    content = re.sub(
        r"window\.addEventListener\('click',e=>\{if\(!e\.target\.closest\('\.profile-dropdown-wrap'\)&&!e\.target\.closest\('#bookModal'\)\)document\.getElementById\('profileMenu'\)\?\.classList\.remove\('open'\)\}\);",
        '',
        content
    )
    content = re.sub(
        r"window\.addEventListener\('click',e=>\{if\(!e\.target\.closest\('\.profile-dropdown-wrap'\)\)document\.getElementById\('profileMenu'\)\?\.classList\.remove\('open'\)\}\);",
        '',
        content
    )
    
    # Inject initProfile call before </body> if not already present
    if 'api.initProfile()' not in content:
        content = content.replace('</body>', INIT_SCRIPT + '\n</body>')
        print(f"  INJECTED initProfile(): {page}")
    
    if content != original:
        with open(path, 'w', encoding='utf-8') as f:
            f.write(content)
        patched += 1
        print(f"  SAVED: {page}")
    else:
        print(f"  UNCHANGED: {page}")

print(f"\nDone. {patched} pages patched.")
