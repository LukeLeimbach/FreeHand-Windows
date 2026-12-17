"""windows/update.ps1 against local repositories. uv and dotnet are stand-ins, so nothing is downloaded or installed."""
import os
import shutil
import subprocess
from pathlib import Path

import pytest

pytestmark = pytest.mark.skipif(os.name != "nt", reason="Windows updater")
SCRIPT = Path(__file__).parents[1] / "windows" / "update.ps1"


def git(cwd, *args):
    return subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@t", *args], cwd=cwd, check=True,
                          capture_output=True, text=True).stdout.strip()


def commit(repo, name, text):
    (repo / name).write_text(text)
    git(repo, "add", ".")
    git(repo, "commit", "-qm", name)


@pytest.fixture
def fork(tmp_path):
    """Microsoft's repository, the fork of it, and the checkout Freehand is installed from."""
    upstream, origin, checkout = (tmp_path / n for n in ("upstream", "origin", "checkout"))
    upstream.mkdir()
    git(upstream, "init", "-qb", "main")
    commit(upstream, "shared.txt", "one")
    git(tmp_path, "clone", "-q", str(upstream), str(origin))
    (origin / "windows").mkdir()
    shutil.copy(SCRIPT, origin / "windows")
    (origin / ".gitignore").write_text("dist/")
    commit(origin, "fork.txt", "fork")
    git(tmp_path, "clone", "-q", str(origin), str(checkout))
    (checkout / "windows/dist").mkdir()
    (checkout / "windows/dist/app.txt").write_text("old")
    tools = tmp_path / "tools"
    tools.mkdir()
    (tools / "uv.cmd").write_text('@if "%1"=="%FAKE_FAILURE%" exit /b 1\n')
    (tools / "dotnet.cmd").write_text('@if "%1"=="%FAKE_FAILURE%" exit /b 1\n@mkdir %6\n@echo new>%6\\app.txt\n')
    return upstream, origin, checkout, tools


def update(fork, *args, failure="none"):
    upstream, _, checkout, tools = fork
    return subprocess.run(
        ["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(checkout / "windows/update.ps1"),
         "-Upstream", str(upstream), *args], capture_output=True, text=True, stdin=subprocess.DEVNULL, timeout=90,
        env={**os.environ, "PATH": f"{tools};{os.environ['PATH']}", "FAKE_FAILURE": failure})


def app(checkout):
    return (checkout / "windows/dist/app.txt").read_text().strip()


def test_it_brings_in_both_microsofts_and_the_forks_changes(fork):
    upstream, origin, checkout, _ = fork
    commit(upstream, "new.txt", "from Microsoft")
    commit(origin, "fix.txt", "from the fork")
    assert update(fork, "-Check").stdout.strip() == "2"
    result = update(fork)
    assert result.returncode == 0, result.stdout + result.stderr
    assert (checkout / "new.txt").exists() and (checkout / "fix.txt").exists() and app(checkout) == "new"
    assert update(fork, "-Check").stdout.strip() == "0"


@pytest.mark.parametrize("failure", ["conflict", "run", "publish", "tool", "dirty"])
def test_a_failed_update_leaves_the_installed_version(fork, failure):
    upstream, origin, checkout, _ = fork
    commit(upstream, "shared.txt", "two")
    if failure == "conflict":
        commit(origin, "shared.txt", "three")
    if failure == "dirty":
        (checkout / "fork.txt").write_text("my edit")
    before = git(checkout, "rev-parse", "HEAD"), git(checkout, "status", "--porcelain")
    result = update(fork, failure=failure)
    assert result.returncode == 1 and "Not updated" in result.stdout, result.stdout + result.stderr
    assert (git(checkout, "rev-parse", "HEAD"), git(checkout, "status", "--porcelain")) == before
    assert app(checkout) == "old"
    assert len(git(checkout, "worktree", "list").splitlines()) == 1
