import os
import time
import shutil
import subprocess
import sqlite3
import requests
import pytest

PROJECT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
BACKEND_DIR = os.path.join(PROJECT_ROOT, "backend")
BACKEND_DLL = os.path.join(BACKEND_DIR, "bin", "Debug", "net10.0", "CareerAI.dll")
PROD_DB = os.path.join(BACKEND_DIR, "careerai.db")
FRONTEND_URL = "http://localhost:3000"
LIVE_BACKEND_URL = "http://localhost:5228"
TEST_BACKEND_URL = "http://localhost:5299"

ISOLATED_DIR = os.path.join(os.path.dirname(__file__), "TestData", "isolated_run")
TEST_DB_PATH = os.path.join(ISOLATED_DIR, "careerai.db")


@pytest.fixture(scope="session")
def test_server():
    """Spin up an isolated CareerAI backend instance on port 5299 with an isolated SQLite DB copy."""
    if os.path.exists(ISOLATED_DIR):
        shutil.rmtree(ISOLATED_DIR, ignore_errors=True)
    os.makedirs(ISOLATED_DIR, exist_ok=True)

    # Hot-backup existing DB (WAL-safe) + appsettings so isolated test run has consistent seeded data
    src_conn = sqlite3.connect(PROD_DB)
    dst_conn = sqlite3.connect(TEST_DB_PATH)
    with dst_conn:
        src_conn.backup(dst_conn)
    dst_conn.close()
    src_conn.close()
    for cfg in ["appsettings.json", "appsettings.Development.json"]:
        src = os.path.join(BACKEND_DIR, cfg)
        if os.path.exists(src):
            shutil.copy2(src, os.path.join(ISOLATED_DIR, cfg))
    wwwroot_src = os.path.join(BACKEND_DIR, "wwwroot")
    if os.path.exists(wwwroot_src):
        shutil.copytree(wwwroot_src, os.path.join(ISOLATED_DIR, "wwwroot"), dirs_exist_ok=True)

    env = os.environ.copy()
    env["ASPNETCORE_ENVIRONMENT"] = "Development"

    proc = subprocess.Popen(
        ["dotnet", BACKEND_DLL, "--urls", TEST_BACKEND_URL],
        cwd=ISOLATED_DIR,
        env=env,
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
    )

    deadline = time.time() + 30
    ready = False
    while time.time() < deadline:
        try:
            r = requests.get(f"{TEST_BACKEND_URL}/api/health", timeout=2)
            if r.status_code == 200:
                ready = True
                break
        except Exception:
            time.sleep(0.5)

    assert ready, "Isolated CareerAI test backend on port 5299 failed to start!"
    yield TEST_BACKEND_URL

    proc.terminate()
    try:
        proc.wait(timeout=8)
    except subprocess.TimeoutExpired:
        proc.kill()


def api_login(base_url: str, email: str, password: str) -> dict:
    r = requests.post(f"{base_url}/api/auth/login", json={"email": email, "password": password}, timeout=10)
    assert r.status_code == 200, f"Login failed for {email}: {r.status_code} {r.text}"
    data = r.json()
    assert data.get("success") is True
    return data["user"]


@pytest.fixture(scope="session")
def test_db_path():
    return TEST_DB_PATH
