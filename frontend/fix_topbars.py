"""
Fix the 4 pages that have duplicate/broken topbar profile sections
"""
import re, os

DIR = r"C:\Users\anshi\Desktop\c#\CareerAI\frontend"

UNIVERSAL_PROFILE_WRAP = '''<div class="profile-dropdown-wrap">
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

INIT_SCRIPT = '''
<script>
document.addEventListener('DOMContentLoaded', function() {
  api.initProfile();
  document.addEventListener('click', function(e) {
    if (!e.target.closest('.profile-dropdown-wrap')) {
      document.getElementById('profileMenu')?.classList.remove('open');
    }
  });
});
</script>
'''

# Fix admin.html - has duplicate dropdown
def fix_admin():
    path = os.path.join(DIR, "admin.html")
    with open(path, 'r', encoding='utf-8') as f:
        content = f.read()
    
    # Remove everything inside topbar-right and replace
    # Find topbar-right block
    old_topbar_right = re.search(r'<div class="topbar-right">(.*?)</div>\s*</header>', content, re.DOTALL)
    if old_topbar_right:
        new_right = f'''<div class="topbar-right">
      <button class="btn btn-green btn-sm" onclick="api.showToast('System report generated!','success')"><i class="fas fa-file-alt"></i> Export Report</button>
      {UNIVERSAL_PROFILE_WRAP}
    </div>
  </header>'''
        content = content[:old_topbar_right.start()] + new_right + content[old_topbar_right.end():]
        print("Fixed admin.html topbar")
    
    # Remove duplicate initProfile if already there
    content = re.sub(r'<script>\ndocument\.addEventListener\(\'DOMContentLoaded\', function\(\) \{\n  api\.initProfile\(\);.*?</script>\n', '', content, flags=re.DOTALL)
    
    # Ensure single initProfile before </body>
    if 'api.initProfile()' not in content:
        content = content.replace('</body>', INIT_SCRIPT + '\n</body>')
    
    with open(path, 'w', encoding='utf-8') as f:
        f.write(content)
    print("Saved admin.html")

# Fix mentor-dashboard.html
def fix_mentor():
    path = os.path.join(DIR, "mentor-dashboard.html")
    with open(path, 'r', encoding='utf-8') as f:
        content = f.read()
    
    old_topbar_right = re.search(r'<div class="topbar-right">(.*?)</div>\s*</header>', content, re.DOTALL)
    if old_topbar_right:
        new_right = f'''<div class="topbar-right">
      <button class="btn btn-green btn-sm" onclick="api.showToast('Loading requests...','success')"><i class="fas fa-inbox"></i> View Requests</button>
      {UNIVERSAL_PROFILE_WRAP}
    </div>
  </header>'''
        content = content[:old_topbar_right.start()] + new_right + content[old_topbar_right.end():]
        print("Fixed mentor-dashboard.html topbar")
    
    content = re.sub(r'<script>\ndocument\.addEventListener\(\'DOMContentLoaded\', function\(\) \{\n  api\.initProfile\(\);.*?</script>\n', '', content, flags=re.DOTALL)
    
    if 'api.initProfile()' not in content:
        content = content.replace('</body>', INIT_SCRIPT + '\n</body>')
    
    with open(path, 'w', encoding='utf-8') as f:
        f.write(content)
    print("Saved mentor-dashboard.html")

# Fix counsellor.html
def fix_counsellor():
    path = os.path.join(DIR, "counsellor.html")
    with open(path, 'r', encoding='utf-8') as f:
        content = f.read()
    
    old_topbar_right = re.search(r'<div class="topbar-right">(.*?)</div>\s*</header>', content, re.DOTALL)
    if old_topbar_right:
        new_right = f'''<div class="topbar-right">
      <button class="btn btn-outline btn-sm" onclick="api.showToast('Oversight report downloaded!','success')"><i class="fas fa-download"></i> Export</button>
      {UNIVERSAL_PROFILE_WRAP}
    </div>
  </header>'''
        content = content[:old_topbar_right.start()] + new_right + content[old_topbar_right.end():]
        print("Fixed counsellor.html topbar")
    
    content = re.sub(r'<script>\ndocument\.addEventListener\(\'DOMContentLoaded\', function\(\) \{\n  api\.initProfile\(\);.*?</script>\n', '', content, flags=re.DOTALL)
    
    if 'api.initProfile()' not in content:
        content = content.replace('</body>', INIT_SCRIPT + '\n</body>')
    
    with open(path, 'w', encoding='utf-8') as f:
        f.write(content)
    print("Saved counsellor.html")

# Fix take-test.html - add profile wrap to topbar-right
def fix_taketest():
    path = os.path.join(DIR, "take-test.html")
    with open(path, 'r', encoding='utf-8') as f:
        content = f.read()
    
    # Add profile wrap at end of topbar-right
    content = content.replace(
        '<button class="btn btn-danger btn-sm" onclick="submitTest()"><i class="fas fa-paper-plane"></i> Submit</button>\n    </div>\n  </header>',
        f'<button class="btn btn-danger btn-sm" onclick="submitTest()"><i class="fas fa-paper-plane"></i> Submit</button>\n      {UNIVERSAL_PROFILE_WRAP}\n    </div>\n  </header>'
    )
    print("Fixed take-test.html topbar")
    
    content = re.sub(r'<script>\ndocument\.addEventListener\(\'DOMContentLoaded\', function\(\) \{\n  api\.initProfile\(\);.*?</script>\n', '', content, flags=re.DOTALL)
    
    if 'api.initProfile()' not in content:
        content = content.replace('</body>', INIT_SCRIPT + '\n</body>')
    
    with open(path, 'w', encoding='utf-8') as f:
        f.write(content)
    print("Saved take-test.html")

fix_admin()
fix_mentor()
fix_counsellor()
fix_taketest()
print("\nAll 4 pages fixed!")
