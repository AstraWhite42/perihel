"""Prefer a matching CHANGELOG section, falling back to commits since the last release."""
import os
from pathlib import Path
import re
import subprocess
import sys
from urllib.parse import quote


def git(*args):
    return subprocess.check_output(["git", *args], text=True).splitlines()


def manual_notes(tag):
    path = Path("CHANGELOG.md")
    if not path.exists():
        return None
    sections = re.split(r"^##[ \t]+(.+)$", path.read_text(encoding="utf-8"), flags=re.M)
    matches = [body.strip() for title, body in zip(sections[1::2], sections[2::2])
               if title.strip() == tag]
    if not matches:
        return None
    if len(matches) != 1 or not matches[0]:
        raise SystemExit(f"Expected one non-empty CHANGELOG.md section for {tag}")
    return matches[0]


def platform(paths):
    mac = any(p.startswith("src/macos/") or p in ("scripts/build-app.sh", "scripts/package.sh") for p in paths)
    win = any(p.startswith("src/windows/") or p == "scripts/package-windows.ps1" for p in paths)
    if mac and win:
        return "macOS 和 Windows"
    if mac or win:
        return "macOS" if mac else "Windows"
    return "项目维护"


def automatic_notes(revision):
    groups = {key: [] for key in ("macOS 和 Windows", "macOS", "Windows", "项目维护")}
    for line in git("log", "--reverse", "--no-merges", "--format=%H%x09%s", revision):
        commit, subject = line.split("\t", 1)
        paths = git("diff-tree", "--root", "--no-commit-id", "--name-only", "-r", commit)
        if paths == ["version.json"]:
            continue
        match = re.fullmatch(r"(\w+)(?:\(([^)]+)\))?!?:\s*(.+)", subject)
        kind, scope, title = match.groups() if match else ("", None, subject)
        label = {"feat": "新增", "fix": "修复"}.get(kind, "更新")
        if scope and scope.lower() not in ("macos", "windows"):
            title = f"{scope} · {title}"
        groups[platform(paths)].append(f"- **{label}** {title}")
    return "\n\n".join(f"## {name}\n\n" + "\n".join(lines) for name, lines in groups.items() if lines)


def main(tag, published):
    previous = next((name for name in git("tag", "--merged", tag, "--sort=-version:refname",
                                         "--list", "v*-build*") if name != tag and name in published), None)
    notes = manual_notes(tag) or automatic_notes(f"{previous}..{tag}" if previous else tag)
    if notes:
        print(notes, end="\n\n")
    repo = f"{os.environ['GITHUB_SERVER_URL']}/{os.environ['GITHUB_REPOSITORY']}"
    if previous:
        print(f"[完整差异]({repo}/compare/{quote(previous)}...{quote(tag)})")
    else:
        print(f"[完整提交记录]({repo}/commits/{quote(tag)})")


if __name__ == "__main__":
    main(sys.argv[1], set(sys.stdin.read().splitlines()))
