"""
Clean up duplicate profile menus and ensure clean topbar across all pages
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

# Get all html files
for fname in os.listdir(DIR):
    if not fname.endswith(".html") or fname in ["index.html", "login.html", "register.html"]:
        continue
    
    fpath = os.path.join(DIR, fname)
    with open(fpath, 'r', encoding='utf-8') as f:
        content = f.read()

    orig = content

    # Find the topbar-right block and replace everything from the first <div class="profile-dropdown-wrap">
    # up to the closing of topbar-right
    # Let's inspect the topbar-right structure:
    # <div class="topbar-right"> ... </div> \s* </header>
    topbar_match = re.search(r'(<div class="topbar-right">)(.*?)(</div>\s*</header>)', content, re.DOTALL)
    if topbar_match:
        prefix = topbar_match.group(1)
        body = topbar_match.group(2)
        suffix = topbar_match.group(3)

        # Retain any extra buttons before the profile-dropdown-wrap (like Take Assessment, Export, etc.)
        btn_match = re.search(r'(.*?)(<div class="profile-dropdown-wrap">.*)', body, re.DOTALL)
        if btn_match:
            extra_buttons = btn_match.group(1).strip()
            # Clean up extra buttons
            new_body = f"\n      {extra_buttons}\n      {CLEAN_PROFILE_WRAP}\n    " if extra_buttons else f"\n      {CLEAN_PROFILE_WRAP}\n    "
        else:
            new_body = f"\n      {CLEAN_PROFILE_WRAP}\n    "

        content = content[:topbar_match.start()] + prefix + new_body + suffix + content[topbar_match.end():]
        print(f"Cleaned topbar in {fname}")

    # Also clean up any lingering second profileMenu
    content = re.sub(r'<i class="fas fa-chevron-down"[^>]*></i>\s*</button>\s*<div class="dropdown-menu" id="profileMenu">.*?</div>\s*</div>', '', content, flags=re.DOTALL)

    if content != orig:
        with open(fpath, 'w', encoding='utf-8') as f:
            f.write(content)
        print(f"Saved {fname}")

print("\nDone cleaning topbars.")
