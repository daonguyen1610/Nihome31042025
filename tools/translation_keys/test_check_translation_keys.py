from __future__ import annotations

import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


SCRIPT = Path(__file__).with_name("check_translation_keys.py").resolve()


class TranslationKeyCheckerCliTests(unittest.TestCase):
    def create_repo(self, seed_entries: list[dict[str, str]], source: str) -> Path:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        root = Path(temporary.name)
        seed_dir = root / "nihomebackend" / "Data" / "Seeds" / "i18n"
        source_dir = root / "nihomeweb" / "src"
        seed_dir.mkdir(parents=True)
        source_dir.mkdir(parents=True)
        (seed_dir / "test.json").write_text(
            json.dumps(seed_entries, ensure_ascii=False),
            encoding="utf-8",
        )
        (source_dir / "Example.tsx").write_text(source, encoding="utf-8")
        return root

    def run_checker(self, repo_root: Path, *arguments: str) -> subprocess.CompletedProcess[str]:
        return subprocess.run(
            [sys.executable, str(SCRIPT), "--repo-root", str(repo_root), *arguments],
            check=False,
            capture_output=True,
            text=True,
            encoding="utf-8",
        )

    def test_missing_key_prints_summary_table_and_fails(self) -> None:
        repo_root = self.create_repo([], 'const label = t("example.missing");')
        report = repo_root / "translation-report.md"

        result = self.run_checker(
            repo_root,
            "--format",
            "markdown",
            "--output",
            str(report),
            "--no-warnings",
        )

        self.assertEqual(1, result.returncode)
        self.assertIn("| Check | Checked | Missing |", result.stdout)
        self.assertIn("| frontend t() literals | 1 | 1 |", result.stdout)
        self.assertIn("`example.missing`", result.stdout)
        self.assertEqual(result.stdout, report.read_text(encoding="utf-8"))

    def test_complete_key_set_returns_success(self) -> None:
        repo_root = self.create_repo(
            [
                {
                    "key": "example.present",
                    "category": "test",
                    "vi": "Ví dụ",
                    "en": "Example",
                    "zh": "示例",
                    "ja": "例",
                }
            ],
            'const label = t("example.present");',
        )

        result = self.run_checker(repo_root, "--no-warnings")

        self.assertEqual(0, result.returncode)
        self.assertIn("all referenced keys are seeded", result.stdout)
        self.assertIn("| frontend t() literals      |       1 |       0 |", result.stdout)
        self.assertIn("| TOTAL                      |       3 |       0 |", result.stdout)

    def test_duplicate_key_fails_even_with_identical_text(self) -> None:
        entry = {"key": "example.dup", "category": "test", "vi": "Ví dụ", "en": "Example", "zh": "示例", "ja": "例"}
        repo_root = self.create_repo([entry, entry], 'const label = t("example.dup");')

        result = self.run_checker(repo_root, "--format", "json")

        self.assertEqual(1, result.returncode)
        missing = json.loads(result.stdout)["missing"]
        self.assertEqual(
            [{"check": "seed-duplicate", "key": "example.dup", "where": "test.json, test.json"}], missing
        )

    def create_backend_type(self, repo_root: Path, source: str) -> None:
        (repo_root / "nihomebackend" / "Models").mkdir(parents=True)
        (repo_root / "nihomebackend" / "Models" / "Kinds.cs").write_text(source, encoding="utf-8")

    def test_declared_values_must_each_be_seeded(self) -> None:
        full = {"category": "test", "vi": "Ví dụ", "en": "Example", "zh": "示例", "ja": "例"}
        repo_root = self.create_repo([{"key": "history.kind.Created", **full}], "")
        self.create_backend_type(
            repo_root,
            "// translation-keys: history.kind.\n"
            "public static class Kinds\n{\n"
            '    public const string Created = "Created";\n'
            '    public const string Reopened = "Reopened";\n}\n',
        )

        result = self.run_checker(repo_root, "--format", "json")

        self.assertEqual(1, result.returncode)
        missing = json.loads(result.stdout)["missing"]
        self.assertEqual(
            [{"check": "be-declared", "key": "history.kind.Reopened", "where": "nihomebackend/Models/Kinds.cs:1"}],
            missing,
        )

    def test_declared_enum_members_are_checked_and_comments_are_ignored(self) -> None:
        full = {"category": "test", "vi": "Ví dụ", "en": "Example", "zh": "示例", "ja": "例"}
        repo_root = self.create_repo(
            [{"key": "status.Open", **full}, {"key": "status.Closed", **full}], ""
        )
        self.create_backend_type(
            repo_root,
            "// translation-keys: status.\n"
            "public enum Status\n{\n"
            "    // Waiting for work.\n"
            "    Open = 0,\n"
            "    Closed = 1, // done\n}\n",
        )

        result = self.run_checker(repo_root, "--no-warnings")

        self.assertEqual(0, result.returncode, result.stdout)
        self.assertIn("| declared dynamic values", result.stdout)
        self.assertRegex(result.stdout, r"\| declared dynamic values\s+\|\s+2 \|\s+0 \|")

    def test_a_type_without_the_marker_is_not_checked(self) -> None:
        repo_root = self.create_repo([], "")
        self.create_backend_type(
            repo_root, 'public static class Kinds\n{\n    public const string Created = "Created";\n}\n'
        )

        result = self.run_checker(repo_root, "--no-warnings")

        self.assertEqual(0, result.returncode, result.stdout)


if __name__ == "__main__":
    unittest.main()
