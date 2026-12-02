# -*- coding: utf-8 -*-
"""Rough longest brace-blocks in GRC2/*.cs (excludes obj/bin). Not Roslyn-precise."""
import re
import pathlib
import sys

ROOT = pathlib.Path(__file__).resolve().parents[1] / "GRC2"


def is_escaped(s: str, index: int) -> bool:
    backslashes = 0
    k = index - 1
    while k >= 0 and s[k] == "\\":
        backslashes += 1
        k -= 1
    return (backslashes % 2) == 1


def braces_on_line(
    s: str, in_block_comment: bool, in_verbatim_str: bool = False
) -> tuple[list[str], bool, bool]:
    """Return (['{'|'}', ...], updated_in_block_comment, updated_in_verbatim_str), ignoring comments and string/verbatim/char literals."""
    out: list[str] = []
    i = 0
    n = len(s)
    in_str: str | None = None
    while i < n:
        c = s[i]
        if in_block_comment:
            if c == "*" and i + 1 < n and s[i + 1] == "/":
                in_block_comment = False
                i += 2
            else:
                i += 1
            continue
        if in_verbatim_str:
            if c == '"':
                if i + 1 < n and s[i + 1] == '"':
                    i += 2
                else:
                    in_verbatim_str = False
                    i += 1
            else:
                i += 1
            continue
        if in_str:
            if c == in_str and not is_escaped(s, i):
                in_str = None
            i += 1
            continue
        if c == "/" and i + 1 < n:
            nxt = s[i + 1]
            if nxt == "/":
                break
            if nxt == "*":
                in_block_comment = True
                i += 2
                continue
        if c == "@" and i + 1 < n and s[i + 1] == '"':
            in_verbatim_str = True
            i += 2
            continue
        if c in ('"', "'"):
            in_str = c
            i += 1
            continue
        if c == "{" or c == "}":
            out.append(c)
        i += 1
    return out, in_block_comment, in_verbatim_str


def scan_file(path: pathlib.Path) -> list[tuple[int, int, int, int]]:
    """Return list of (span_lines, start_line, end_line, depth_at_open)."""
    text = path.read_text(encoding="utf-8", errors="replace")
    lines = text.splitlines()
    blocks = []
    d = 0
    st: list[tuple[int, int]] = []  # (start_line_1based, depth_before_open)
    in_block_comment = False
    in_verbatim_str = False
    line_no = 0
    for raw in lines:
        line_no += 1
        braces, in_block_comment, in_verbatim_str = braces_on_line(raw, in_block_comment, in_verbatim_str)
        for br in braces:
            if br == "{":
                st.append((line_no, d))
                d += 1
            else:
                if not st:
                    d = max(0, d - 1)
                    continue
                start_ln, depth_open = st.pop()
                end_ln = line_no
                span = end_ln - start_ln + 1
                # depth_open==2: brace opened inside class body (methods, nested types, big field inits)
                if span >= 30 and depth_open == 2:
                    blocks.append((span, start_ln, end_ln, depth_open))
                d -= 1
    return blocks


def main() -> None:
    all_blocks: list[tuple[int, int, int, int, pathlib.Path]] = []
    for p in sorted(ROOT.rglob("*.cs")):
        rel = str(p)
        if "\\obj\\" in rel or "/obj/" in rel or "\\bin\\" in rel or "/bin/" in rel:
            continue
        try:
            for span, a, b, dep in scan_file(p):
                all_blocks.append((span, a, b, dep, p))
        except OSError as e:
            print("skip", p, e, file=sys.stderr)

    all_blocks.sort(key=lambda x: (-x[0], str(x[4])))
    seen = set()
    out = []
    for span, a, b, dep, p in all_blocks:
        key = (p, a, b)
        if key in seen:
            continue
        seen.add(key)
        out.append((span, a, b, dep, p))
        if len(out) >= 30:
            break

    print("span  lines  depth  file")
    for span, a, b, dep, p in out:
        rel = p.relative_to(ROOT.parent)
        print(f"{span:4d}  L{a}-L{b}  d={dep}  {rel}")


if __name__ == "__main__":
    main()
