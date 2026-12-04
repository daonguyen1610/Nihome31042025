#!/usr/bin/env python3
"""Scan prose for phrases in banned.txt, em dashes, exclamation marks and emoji.

Usage: check.py FILE...   (or text on stdin)
       check.py --self-test
Exit code 1 when anything is found. Fenced code blocks and `inline code` are skipped.
"""
import pathlib
import re
import sys

HERE = pathlib.Path(__file__).resolve().parent
SENTENCE_START = r"(?:^|[.?!:]\s+|^\s*(?:[-*>]|\d+\.)\s+)"
FIXED = [
    (re.compile(r"—"), "dấu gạch ngang dài (—)"),
    (re.compile(r"\s–\s"), "dấu gạch ngang vừa ( – ) làm dấu ngắt câu"),
    (re.compile(r"!(?=\s|$)"), "dấu chấm than"),
    (re.compile("[\U0001F300-\U0001FAFF☀-➿⭐✅]"), "emoji"),
]


def load_rules(path=HERE / "banned.txt"):
    rules = []
    for raw in path.read_text(encoding="utf-8").splitlines():
        line = raw.strip()
        if not line or line.startswith("#"):
            continue
        if line.startswith("re:"):
            pattern, label = line[3:].strip(), line[3:].strip()
        elif line.startswith("start:"):
            phrase = line[6:].strip()
            pattern, label = SENTENCE_START + re.escape(phrase) + r"(?!\w)", f"{phrase} (đầu câu)"
        else:
            pattern, label = r"(?<!\w)" + re.escape(line) + r"(?!\w)", line
        rules.append((re.compile(pattern, re.IGNORECASE), label))
    return rules + FIXED


def scan(text, rules):
    """Return (line_number, label, line) for every rule hit outside code."""
    hits, in_fence = [], False
    for number, line in enumerate(text.splitlines(), 1):
        if line.lstrip().startswith(("```", "~~~")):
            in_fence = not in_fence
            continue
        if in_fence:
            continue
        prose = re.sub(r"`[^`]*`", "", line)
        hits += [(number, label, line.strip()) for rx, label in rules if rx.search(prose)]
    return hits


def self_test():
    rules = load_rules()
    found = lambda text: {label for _, label, _ in scan(text, rules)}
    assert "delve" in found("We delve into it.")
    assert "delve" not in found("We delved? no: `delve` in code.")
    assert "additionally (đầu câu)" in found("Done. Additionally, it works.")
    assert "additionally (đầu câu)" not in found("It was additionally tested.")
    assert "dấu gạch ngang dài (—)" in found("Fast — and cheap.")
    assert not found("Năm 2023–2024 dùng lệnh x != y.")
    assert any("không chỉ" in label for label in found("Không chỉ nhanh mà còn rẻ."))
    assert "sử dụng" in found("Người dùng sử dụng app.")
    assert not found("```\nWe delve — here!\n```")
    assert "emoji" in found("Xong rồi ✅")
    print(f"self-test ok ({len(rules)} rules)")


def main(argv):
    if argv == ["--self-test"]:
        self_test()
        return 0
    rules = load_rules()
    sources = [(name, pathlib.Path(name).read_text(encoding="utf-8")) for name in argv] or [("<stdin>", sys.stdin.read())]
    total = 0
    for name, text in sources:
        for number, label, line in scan(text, rules):
            total += 1
            print(f"{name}:{number}: [{label}] {line[:160]}")
    print(f"{total} chỗ cần sửa" if total else "Sạch: không có cụm cấm.", file=sys.stderr)
    return 1 if total else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
