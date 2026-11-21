"""Does every relative Markdown link in a document point at a file that exists?

The four existing documentation checkers ask about `file:line` citations and about
`tools/`-style paths a reader is told to run. None of them looks at a link target,
so `docs/README.md` could advertise a document that had been deleted and every
checker still printed OK. It did exactly that: the index kept listing an
append-only history record for a full release after the file was gone, because
the checker that would have noticed was excluding that file by name.

Two rules, both for defects this repository accumulated:

  L1  A relative link target must resolve. Absolute URLs are not fetched -- this
      checker answers "does the repository contain this", not "is the web up".

  L2  Every document under docs/ must be reachable from docs/README.md. An
      unreachable document is not documentation; nobody will read it, and it will
      describe a tree that has moved on because nothing points at it.

Exit codes: 0 clean, 1 findings, 2 nothing parsed. The third matters: a scan that
stops resolving must not read as a clean bill of health.
"""
from __future__ import annotations

import io
import os
import re
import sys

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

SKIP_DIRS = {"bin", "obj", "dist", "libs", "node_modules", ".git", "_work", "packages"}

LINK = re.compile(r"\]\(([^)]+)\)")
FENCE = re.compile(r"^```.*?^```", re.M | re.S)


def documents() -> list[str]:
    """Every document the other documentation checkers own."""
    out: list[str] = []
    for base in ("docs", "specs"):
        for root, dirs, files in os.walk(os.path.join(REPO, base)):
            dirs[:] = [d for d in dirs if d not in SKIP_DIRS]
            for name in sorted(files):
                if name.endswith(".md"):
                    out.append(os.path.relpath(os.path.join(root, name), REPO))
    for name in ("README.md", "AGENTS.md", "CONTEXT.md"):
        if os.path.isfile(os.path.join(REPO, name)):
            out.append(name)
    for root, dirs, files in os.walk(os.path.join(REPO, "src")):
        dirs[:] = [d for d in dirs if d.lower() not in {"bin", "obj", "packages"}]
        for name in sorted(files):
            if name.lower() == "readme.md":
                out.append(os.path.relpath(os.path.join(root, name), REPO))
    data_docs = os.path.join(REPO, "data", "docs")
    if os.path.isdir(data_docs):
        for name in sorted(os.listdir(data_docs)):
            if name.endswith(".md"):
                out.append(os.path.join("data", "docs", name))
    return out


def link_targets(text: str):
    """Relative link targets, outside fenced code blocks."""
    body = FENCE.sub("", text)
    for match in LINK.finditer(body):
        raw = match.group(1).strip()
        if not raw or raw.startswith(("#", "http://", "https://", "mailto:", "file:")):
            continue
        yield raw


def main() -> int:
    docs = documents()
    if not docs:
        print("FAIL: no documents found -- the scan paths are wrong, not the docs")
        return 2

    broken: list[tuple[str, int, str, str]] = []
    seen = 0
    for rel in docs:
        path = os.path.join(REPO, rel.replace("/", os.sep))
        try:
            text = io.open(path, encoding="utf-8-sig", errors="replace").read()
        except OSError as exc:
            print(f"FAIL: cannot read {rel}: {exc}")
            return 2
        for raw in link_targets(text):
            seen += 1
            target = raw.split("#", 1)[0].strip()
            if not target:
                continue
            resolved = os.path.normpath(os.path.join(os.path.dirname(path), target))
            if not os.path.exists(resolved):
                line = text[: text.find(raw)].count("\n") + 1
                broken.append((rel, line, raw, os.path.relpath(resolved, REPO)))

    if seen == 0:
        print("FAIL: parsed zero links -- the pattern stopped matching, which must")
        print("      not read as 'nothing is broken'.")
        return 2

    # L2: reachability from each tree's own index.
    unreachable: list[str] = []
    for base in ("docs", "specs"):
        index = os.path.join(REPO, base, "README.md")
        index_rel = os.path.join(base, "README.md")
        if not os.path.isfile(index):
            continue
        text = io.open(index, encoding="utf-8-sig").read()
        linked = {os.path.normpath(t.split("#", 1)[0]) for t in link_targets(text)}
        for rel in docs:
            if not rel.startswith(base + os.sep) or rel == index_rel:
                continue
            name = os.path.basename(rel)
            # An index links siblings by bare filename; a document in a
            # subdirectory is reachable either by its path or by a directory
            # entry that resolves to a file inside it.
            if name in linked or rel in linked:
                continue
            if any(entry.startswith(os.path.dirname(rel)) for entry in linked if entry):
                continue
            unreachable.append(rel)

    if broken:
        for rel, line, raw, missing in broken:
            print(f"{rel}:{line} links {raw} -- resolves to {missing}, which does not exist")
    if unreachable:
        for rel in unreachable:
            print(f"{os.path.dirname(rel)}/README.md does not link {rel} -- an unreachable document is not documentation")

    if broken or unreachable:
        print()
        print(f"FAIL: {len(broken)} broken link(s), {len(unreachable)} unreachable document(s),"
              f" out of {seen} link(s) across {len(docs)} document(s).")
        return 1

    print(f"OK: {seen} relative link(s) across {len(docs)} document(s), all resolve,"
          f" every docs/ document is reachable from docs/README.md")
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    raise SystemExit(main())
