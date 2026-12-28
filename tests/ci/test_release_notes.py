import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


SCRIPT = Path(__file__).resolve().parents[2] / "scripts/release-notes.py"


class ReleaseNotesTest(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.repo = Path(tmp.name)
        self.git("init", "-q")
        self.git("config", "user.name", "Test")
        self.git("config", "user.email", "test@example.invalid")
        self.git("config", "commit.gpgsign", "false")
        self.git("config", "tag.gpgsign", "false")
        self.commit("feat: earlier", "README.md")
        self.git("tag", "v1.0-build1")
        self.commit("feat: new quota", "src/macos/View.swift")
        self.git("tag", "v1.1-build2")
        self.commit("fix: layout", "src/windows/View.cs")
        self.commit("chore: version bump", "version.json")
        self.git("tag", "v1.1-build3")

    def git(self, *args):
        subprocess.run(["git", *args], cwd=self.repo, check=True)

    def commit(self, message, name):
        path = self.repo / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(message, encoding="utf-8")
        self.git("add", name)
        self.git("commit", "-qm", message)

    def notes(self, changelog):
        (self.repo / "CHANGELOG.md").write_text(changelog, encoding="utf-8")
        return subprocess.run([sys.executable, SCRIPT, "v1.1-build3"], cwd=self.repo, text=True,
                              env=dict(os.environ, GITHUB_SERVER_URL="https://github.com", GITHUB_REPOSITORY="test/app"),
                              input="v1.0-build1\n", capture_output=True)

    def test_fallback_uses_published_ancestor(self):
        result = self.notes("## v1.0-build1\nOld")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("## macOS\n\n- **新增** new quota", result.stdout)
        self.assertIn("## Windows\n\n- **修复** layout", result.stdout)
        self.assertNotIn("earlier", result.stdout)
        self.assertNotIn("version bump", result.stdout)
        self.assertIn("compare/v1.0-build1...v1.1-build3", result.stdout)

    def test_manual_section(self):
        result = self.notes("## v1.1-build3\n### macOS\nHighlights\n## v1.0-build1\nOld")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue(result.stdout.startswith("### macOS\nHighlights\n\n[完整差异]"))
        self.assertNotIn("Old", result.stdout)

    def test_invalid_section(self):
        for entry in ("## v1.1-build3\n", "## v1.1-build3\nA\n## v1.1-build3\nB"):
            self.assertNotEqual(self.notes(entry).returncode, 0)


if __name__ == "__main__":
    unittest.main()
