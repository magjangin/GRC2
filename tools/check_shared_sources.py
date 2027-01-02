"""리듬게임 모드 아홉 곳이 복사해 쓰는 소스가 서로 같은지 대조한다.

BmsControlFlow.cs(아홉 곳)·HudMotion.cs(다섯 곳)는 namespace만 다르고 내용이 같아야 한다. 한 레포에서만 고치면
같은 채보가 게임마다 다르게 읽히는데, 레포별 시험으로는 드러나지 않는다. 고친 뒤 이 도구를 한 번 돌린다.

    python tools/check_shared_sources.py            # 이 레포의 상위 폴더에서 형제 레포를 찾는다
    python tools/check_shared_sources.py <상위 폴더>

종료 코드: 0 = 모두 같음, 1 = 어긋남, 2 = 견줄 파일이 둘이 안 됨. 받아 두지 않은 레포는 건너뛰고 이름을 알린다.
"""
import difflib
import re
import sys
from pathlib import Path

REPOS = {
    "DEFLATE custom chart": "DEFLATE custom chart/Core",
    "GRC2": "GRC2",
    "KALPA CosmicSymphony-unity-il2cpp": "mod",
    "PLATiNA LAB-unity-il2cpp": "mod",
    "PUMP IT UP RISE-unity-il2cpp": "mod",
    "STARGAZER custom chart": "STARGAZER custom chart/src",
    "Sixtar Gate STARTRAIL-unity-il2cpp": "mod",
    "sxtg2": "sxtg2-mod",
    "UNBEATABLE custom mode": "UNBEATABLE custom mode",
}
# TextNormalizer.cs는 이름만 같고 레포마다 기능이 조금씩 달라(숫자 글 해석 유무 등) 넣지 않는다.
SHARED = ("BmsControlFlow.cs", "HudMotion.cs")
BUILD_FOLDERS = {"bin", "obj"}


def normalize(text):
    """namespace 이름·선언 방식(중괄호/파일 범위)·들여쓰기·줄바꿈 차이를 지운다."""
    lines = [line.strip() for line in text.lstrip("\ufeff").splitlines()]
    block_scoped = False
    body = []
    for line in lines:
        if re.match(r"namespace\s+[\w.]+", line):
            block_scoped = not line.endswith(";")
            continue
        if line:
            body.append(line)
    if block_scoped:
        body.remove("{")
        body.pop()
    return body


def find(root, name):
    return [p for p in sorted(root.rglob(name)) if not BUILD_FOLDERS & set(p.relative_to(root).parts)]


def main(argv):
    base = Path(argv[1]) if len(argv) > 1 else Path(__file__).resolve().parents[2]
    missing = [repo for repo in REPOS if not (base / repo).is_dir()]
    if missing:
        print("받아 두지 않아 건너뜀:", ", ".join(missing))
    differs = compared = 0
    for name in SHARED:
        copies = [(repo, path) for repo, sub in REPOS.items() if (base / repo / sub).is_dir() for path in find(base / repo / sub, name)]
        if len(copies) < 2:
            continue
        compared += 1
        groups = {}
        for repo, path in copies:
            groups.setdefault(tuple(normalize(path.read_text(encoding="utf-8"))), []).append(repo)
        if len(groups) == 1:
            print(f"[같음] {name}: {len(copies)}곳")
            continue
        differs += 1
        ordered = sorted(groups.items(), key=lambda item: -len(item[1]))
        reference, holders = ordered[0]
        print(f"[다름] {name}: 기준 = {', '.join(holders)}")
        for lines, repos in ordered[1:]:
            print(f"  - {', '.join(repos)}")
            diff = list(difflib.unified_diff(reference, lines, lineterm="", n=0))[2:]
            for line in diff[:12]:
                print("      " + line)
            if len(diff) > 12:
                print(f"      … 외 {len(diff) - 12}줄")
    if compared == 0:
        print("견줄 형제 레포가 없습니다:", base)
        return 2
    return 1 if differs else 0


if __name__ == "__main__":
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main(sys.argv))
