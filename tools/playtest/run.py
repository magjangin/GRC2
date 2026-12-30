"""실기 자동 점검: 시험 곡을 만들어 게임 안에서 치고, 게임이 쓴 노트 시각을 따로 계산한 값과 비교한다.

  python tools/playtest/run.py [--game "<게임 폴더>"] [--dll "<시험할 모드 DLL>"]

시험 곡에는 연음(5·7), 변박(채널 02), 변속(03·08), 정지(09)가 섞여 있다. 자동 재생이 아니라 게임의 키 입력 함수로 직접 치며,
앞 절반은 20ms 늦게, 뒤 절반은 20ms 빠르게 쳐서 판정바까지 확인한다. 약 2분 걸리고 게임 창이 뜨지만 다른 창을 써도 된다.
소리는 나지 않고, 게임 저장 파일에는 아무것도 쓰지 않는다.
설정·시험 곡·자동 진행 모드는 끝나면(실패해도) 원래대로 되돌린다. --dll 로 넣은 모드 DLL 만 남는다.
"""
import argparse, math, pathlib, random, re, shutil, struct, subprocess, sys, time, wave

HERE = pathlib.Path(__file__).resolve().parent
EXE = 'GUNVOLT_RECORDS_Cychronicle.exe'
CONFIG = 'savecustomkey/config.txt'
MOD_DLL = 'GRC2.dll'
SETTINGS = {'AutoPlay': '0', 'AllPerfect': '0', 'BlockSave': '1', 'EnableJudgmentBar': '1'}
INFO = '곡 제목 : 000 playtest\n아티스트 : test\n난이도 : easy, normal, hard, expert\n캐릭터 : 르호\neasy = 1\nnormal = 1\nhard = 1\nexpert = 1\n'
MAX_ERROR_MS = 1.0
WORST_JUDGE = 1  # 20ms쯤 빗나가게 치므로 PERFECT(0)·GREAT(1)까지 정상


def make_song(folder):
    """BMS 를 쓰면서 노트 시각을 같은 순서로 따로 더해 간다(모드의 해석기를 쓰지 않는 독립 계산)."""
    r = random.Random(11)
    bpms, stops = {1: 97.5, 2: 133.33, 3: 222.2}, {1: 24, 2: 48, 3: 96}
    ratios = [0.875, 1.25, 0.75, 1 / 3, 0.9375]
    bpm, t, times = 150.0, 0.0, []
    lines = ['#PLAYER 3', '#TITLE 000 playtest', '#ARTIST test', '#BPM 150', '#PLAYLEVEL 1', '#LNTYPE 1',
             '#WAV01 touch.wav', '#WAV10 music.ogg']
    lines += [f'#BPM0{i} {v}' for i, v in bpms.items()] + [f'#STOP0{i} {v}' for i, v in stops.items()]
    for m in range(26):
        ratio = 1.0
        if m % 4 == 2:
            ratio = ratios[(m // 4) % 5]
            lines.append(f'#{m:03}02:{ratio}')
        g = r.choice([4, 5, 7, 8, 12, 16, 24])
        row = {c: ['00'] * g for c in ('03', '08', '09', '11', '14')}
        for k in range(g):
            if m > 1 and r.randrange(g * 2) == 0:
                bpm = r.randrange(90, 240)
                row['03'][k] = f'{bpm:02X}'
            if m > 1 and r.randrange(g * 2) == 0:
                i = r.randrange(1, 4)
                row['08'][k], bpm = f'0{i}', bpms[i]
            for lane in ('11', '14'):  # 왼쪽·오른쪽 한 줄씩
                if m > 0 and r.randrange(6) == 0:
                    row[lane][k] = '01'
                    times.append(t)
            if m > 1 and r.randrange(g * 3) == 0:
                i = r.randrange(1, 4)
                row['09'][k] = f'0{i}'
                t += stops[i] / 192 * 240 / bpm
            t += ratio / g * 240 / bpm
        lines += [f'#{m:03}{c}:' + ''.join(v) for c, v in row.items() if any(x != '00' for x in v)]
    folder.mkdir()
    (folder / 'hwa2.bms').write_text('\r\n'.join(lines) + '\r\n', encoding='utf-8', newline='')
    (folder / 'info.txt').write_text(INFO, encoding='utf-8')
    for name, seconds in (('music.wav', int(t) + 6), ('touch.wav', 1)):
        with wave.open(str(folder / name), 'wb') as w:
            w.setparams((2, 2, 48000, 0, 'NONE', ''))
            w.writeframes(b''.join(struct.pack('<hh', *(int(2000 * math.sin(i * 0.03)),) * 2) for i in range(48000 * seconds)))
    return sorted(times)


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('--game', type=pathlib.Path, default=pathlib.Path(r'H:\GUNVOLT RECORDS Cychronicle hwa'))
    p.add_argument('--dll', type=pathlib.Path, help='Mods 에 넣고 시험할 모드 DLL (생략하면 지금 설치된 것)')
    p.add_argument('--timeout', type=int, default=200)
    a = p.parse_args()
    if EXE.lower() in subprocess.run(['tasklist'], capture_output=True, text=True, errors='replace').stdout.lower():
        sys.exit('게임이 이미 실행 중입니다. 끄고 다시 실행하세요.')
    song, notes = a.game / 'hwa' / '000 playtest', a.game / 'UserData' / 'playtest-notes.txt'
    driver, log = a.game / 'Mods' / 'zz_playtest.dll', a.game / 'MelonLoader' / 'Latest.log'
    if song.exists():
        sys.exit(f'{song} 가 이미 있습니다. 지난 점검이 남긴 것이면 지우고 다시 실행하세요.')
    subprocess.run(['dotnet', 'build', str(HERE / 'playtest.csproj'), '-c', 'Release', '-v', 'q', '-nologo', f'-p:GameDir={a.game}'], check=True)
    saved = {f: f.read_bytes() for f in (a.game / x for x in [CONFIG]) if f.exists()}
    game = None
    try:
        expected = make_song(song)
        text = saved[a.game / CONFIG].decode('utf-8-sig')
        for k, v in SETTINGS.items():
            text, n = re.subn(rf'(?mi)^({k}\s*=[ \t]*)[^\r\n]*', rf'\g<1>{v}', text)
            if n != 1:
                sys.exit(f'{CONFIG} 에서 {k} 를 찾지 못했습니다.')
        (a.game / CONFIG).write_bytes(text.encode('utf-8-sig'))
        if a.dll:
            shutil.copy2(a.dll, a.game / 'Mods' / MOD_DLL)
        shutil.copy2(HERE / 'bin/Release/net472/zz_playtest.dll', driver)
        log.unlink(missing_ok=True)
        game = subprocess.Popen([str(a.game / EXE), '--melonloader.hideconsole'], cwd=a.game, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        end, seen = time.time() + a.timeout, ''
        while time.time() < end and game.poll() is None and not re.search(r'\[playtest\] (DONE|FAIL)', seen):
            time.sleep(1)
            seen = log.read_text(encoding='utf-8', errors='replace') if log.exists() else ''
        got = sorted(tuple(map(float, x.split())) for x in notes.read_text().splitlines()) if notes.exists() else None
    finally:
        if game and game.poll() is None:
            game.kill()
            game.wait(20)
        for f, b in saved.items():
            f.write_bytes(b)
        shutil.rmtree(song, ignore_errors=True)
        for f in (driver, notes):
            f.unlink(missing_ok=True)
    if got is None:
        print('\n'.join(seen.splitlines()[-8:]))
        sys.exit('FAIL 결과 화면까지 가지 못했습니다(위는 로그 끝부분).')
    if len(got) != len(expected):
        near = lambda t, others: any(abs(t - o) < 0.002 for o in others)
        times = [g[0] for g in got]
        print('  계산에만 있음(초):', [round(e, 3) for e in expected if not near(e, times)][:10])
        print('  게임에만 있음(초, 판정):', [(round(g[0], 3), int(g[1])) for g in got if not near(g[0], expected)][:10])
        print('  게임에 두 번 나옴(초, 판정):', [(round(b[0], 3), int(a[1]), int(b[1])) for a, b in zip(got, got[1:]) if abs(a[0] - b[0]) < 0.002 and sum(abs(e - b[0]) < 0.002 for e in expected) < 2][:10])
        sys.exit(f'FAIL 노트 수가 다릅니다: 계산 {len(expected)}, 게임 {len(got)}')
    stops = [(float(s), float(ms)) for s, ms in re.findall(r'\[playtest\] 멈춤 ([\d.]+) (\d+)', seen)]
    for s, ms in stops[:12]:
        print(f'  게임이 멈춤: {s:.3f}초부터 {ms:.0f}ms')
    worst = max(abs(g[0] - e) * 1000 for g, e in zip(got, expected))
    missed = [g for g in got if g[1] > WORST_JUDGE]
    # 플레이 중 멈춤이 찍히면 모드부터 볼 것. 공식 곡에서도 멈춘다고 게임 탓이 아니다(판정바는 공식 곡에도 뜬다).
    # 0.15.7까지 첫 판정 때 70ms쯤 멈춘 것은 판정 라벨의 글꼴을 그때 처음 읽어서였다(GameHud.WarmUpLabel).
    for at, judge, pressed, frame in missed:
        print(f'  놓침 {at:.3f}초 판정 {int(judge)}: ' + ('치기 전에 지나감' if pressed != pressed else f'{pressed:+.1f}ms에 침, 그 프레임 길이 {frame:.1f}ms'))
    print(f'{"PASS" if worst <= MAX_ERROR_MS and not missed else "FAIL"} 노트 {len(got)}개, 시각 오차 최대 {worst:.3f}ms, 놓친 노트 {len(missed)}개')
    sys.exit(worst > MAX_ERROR_MS or bool(missed))


if __name__ == '__main__':
    main()
