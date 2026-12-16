<#
.SYNOPSIS
  GRC2 릴리즈 스크립트 (게임이 설치된 PC에서 실행 — 빌드·테스트에 게임 DLL이 필요해 클라우드/CI에서는 불가).

.DESCRIPTION
  1) 버전 일치 확인: AssemblyVersion(앞 3자리) = AssemblyFileVersion = MelonInfo = CHANGELOG.md 최상단 ## [버전]
  2) tools\check_game_version.ps1 (설치본이 검증 기준 빌드와 다르면 경고만. -Publish면 게시하지 않고 멈춤 — 41차 감사 R26)
  3) dotnet build -c Release + dotnet test (전부 통과해야 함)
  4) dist\GRC2.dll 복사 + SHA256 + 릴리즈 노트 초안(dist\release-notes-v<버전>.md, 검증한 게임 빌드 포함)
  -Publish: main이 origin/main과 같고 작업 트리가 깨끗한지 확인 → 태그 v<버전> 푸시 → gh release create (첨부: GRC2.dll)
  -Deploy: (게시가 있으면 게시 뒤에) dist\GRC2.dll을 <GamePath>\Mods\GRC2.dll로 복사하고 SHA256·파일 버전이 같은지 확인합니다.
           게임이 실행 중이면 DLL이 잠겨 있으므로 복사하지 않고 실패합니다(2026-12-07, 38차 감사, R24).

.EXAMPLE
  .\tools\release.ps1
  .\tools\release.ps1 -Publish
  .\tools\release.ps1 -Publish -Deploy
  .\tools\release.ps1 -GamePath "D:\SteamLibrary\steamapps\common\GUNVOLT RECORDS Cychronicle"
#>
param(
    [switch]$Publish,
    [switch]$Deploy,
    [string]$GamePath = $(if ($env:GRC2_GAME_PATH) { $env:GRC2_GAME_PATH } else { 'H:\GUNVOLT RECORDS Cychronicle hwa' })
)

$ErrorActionPreference = 'Stop'
$GamePath = $GamePath.Trim('"', "'").TrimEnd('\', '/')
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$asmInfo = Join-Path $root 'GRC2\Properties\AssemblyInfo.cs'
$changelog = Join-Path $root 'CHANGELOG.md'

# ── 1. 버전 일치 ──
$asmText = Get-Content -Raw -Encoding UTF8 $asmInfo
$asmVer = ([regex]::Match($asmText, 'AssemblyVersion\("([0-9]+\.[0-9]+\.[0-9]+)')).Groups[1].Value
$fileVer = ([regex]::Match($asmText, 'AssemblyFileVersion\("([0-9]+\.[0-9]+\.[0-9]+)')).Groups[1].Value
# MelonInfo(typeof(…), "이름", "버전", "작성자") — typeof(…)의 닫는 괄호를 건너뛰고 세 번째 인자(첫 문자열 뒤의 버전)를 읽습니다.
# 예전 정규식 'MelonInfo\([^)]*?"…"'는 typeof의 ')'에서 멈춰 항상 빈 값이었습니다(2026-11-23 첫 실행에서 발견).
$melonVer = ([regex]::Match($asmText, 'MelonInfo\(\s*typeof\([^)]*\)\s*,\s*"[^"]*"\s*,\s*"([0-9]+\.[0-9]+\.[0-9]+)"')).Groups[1].Value
$logVer = ([regex]::Match((Get-Content -Raw -Encoding UTF8 $changelog), '(?m)^## \[([0-9.]+)\]')).Groups[1].Value
if (-not $asmVer -or $asmVer -ne $fileVer -or $asmVer -ne $melonVer -or $asmVer -ne $logVer) {
    throw "버전 불일치: AssemblyVersion=$asmVer, AssemblyFileVersion=$fileVer, MelonInfo=$melonVer, CHANGELOG=$logVer"
}
$parsedVer = [version]$asmVer
if ($parsedVer.Build -ge 50) {
    throw "패치 번호($($parsedVer.Build))가 50 이상입니다. 마이너 버전을 올려 $($parsedVer.Major).$($parsedVer.Minor + 1).0 으로 설정하세요."
}
$tag = "v$asmVer"
Write-Host "버전 $asmVer 확인 (AssemblyInfo / MelonInfo / CHANGELOG 일치)"

# ── 2. 게임 버전 점검(경고만) ──
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'check_game_version.ps1') -GamePath $GamePath
$gameCheck = $LASTEXITCODE
if ($gameCheck -eq 2) {
    Write-Warning "게임 경로 또는 파일을 찾지 못해 버전 점검을 건너뛰었습니다: $GamePath"
} elseif ($gameCheck -ne 0) {
    # 릴리즈 노트는 GameCompatibility의 기준 빌드를 "검증한 게임 버전"으로 적습니다. 설치본이 그 기준과 다른 채로 게시하면
    # 노트가 사실과 달라집니다(R26). 새 빌드에 맞췄다면 업데이트_대응_가이드 3단계 6번(기준 값 갱신)을 먼저 합니다.
    if ($Publish) {
        throw "설치본이 검증 기준 빌드와 달라 게시하지 않습니다. 업데이트_대응_가이드.md 3단계를 마치고 GameCompatibility 기준 값을 갱신한 뒤 다시 실행하세요."
    }
    Write-Warning "설치본이 검증 기준 빌드와 다릅니다. 업데이트_대응_가이드.md를 먼저 확인하세요."
}

# ── 3. 빌드 + 테스트 ──
& dotnet build (Join-Path $root 'GRC2.sln') -c Release -nologo "-p:GamePath=$GamePath"
if ($LASTEXITCODE -ne 0) { throw '빌드 실패' }
$prevGrc2GamePath = $env:GRC2_GAME_PATH
$env:GRC2_GAME_PATH = $GamePath
try {
    & dotnet test (Join-Path $root 'GRC2.Tests\GRC2.Tests.csproj') -c Release --no-build -nologo "-p:GamePath=$GamePath"
    if ($LASTEXITCODE -ne 0) { throw '테스트 실패' }
}
finally {
    if ($null -eq $prevGrc2GamePath) {
        Remove-Item Env:GRC2_GAME_PATH -ErrorAction SilentlyContinue
    } else {
        $env:GRC2_GAME_PATH = $prevGrc2GamePath
    }
}

$dll = Join-Path $root 'GRC2\bin\Release\net472\GRC2.dll'
if (-not (Test-Path $dll)) { throw "DLL을 찾을 수 없습니다: $dll" }

# ── 4. 산출물 + 노트 ──
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$distDll = Join-Path $dist 'GRC2.dll'
Copy-Item $dll $distDll -Force
$dllSha = (Get-FileHash $distDll -Algorithm SHA256).Hash.ToLower()

$section = [regex]::Match((Get-Content -Raw -Encoding UTF8 $changelog), "(?ms)^## \[$([regex]::Escape($asmVer))\][^\n]*\n(.*?)(?=^## \[|\z)").Groups[1].Value.Trim()
if ([string]::IsNullOrWhiteSpace($section)) { throw "CHANGELOG.md에서 ## [$asmVer] 릴리즈 노트 본문을 찾지 못했습니다." }
$compatPath = Join-Path $root 'GRC2\Core\GameCompatibility.cs'
$compatText = if (Test-Path $compatPath) { Get-Content -Raw -Encoding UTF8 $compatPath } else { '' }
function Get-TestedValue([string]$name) {
    return [regex]::Match($compatText, $name + '\s*=\s*"([^"]+)"').Groups[1].Value
}
$testedMelon = Get-TestedValue 'TestedMelonLoaderVersion'
if ([string]::IsNullOrWhiteSpace($testedMelon)) { $testedMelon = '0.7.3' }
# 릴리즈마다 어떤 게임 빌드에서 검증했는지 남깁니다. 게임이 업데이트됐을 때 사용자가 이 DLL이 새 빌드용인지 알 수 있습니다(R26).
$testedBuild = Get-TestedValue 'TestedBuildId'
$testedMvid = Get-TestedValue 'TestedAssemblyMvid'
$testedUnity = Get-TestedValue 'TestedUnityVersion'
if ([string]::IsNullOrWhiteSpace($testedBuild) -or [string]::IsNullOrWhiteSpace($testedMvid) -or [string]::IsNullOrWhiteSpace($testedUnity)) {
    throw "GameCompatibility.cs에서 기준 빌드 값(TestedBuildId/TestedAssemblyMvid/TestedUnityVersion)을 읽지 못했습니다."
}
$gameCheckNote = switch ($gameCheck) {
    0 { '릴리즈를 만든 PC의 게임에서 위 값과 같음을 확인했습니다(`tools\check_game_version.ps1`).' }
    2 { '릴리즈를 만든 PC에서 게임 파일을 찾지 못해 설치본과 대조하지 못했습니다.' }
    default { '릴리즈를 만든 PC의 게임은 위 값과 달랐습니다(게시하지 않은 초안).' }
}

$prevTagEap = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
try { $prevTag = ((git describe --tags --abbrev=0 2>$null) | Out-String).Trim() }
finally { $ErrorActionPreference = $prevTagEap }
$compare = if ($prevTag -and $prevTag -ne $tag) { "`n**전체 변경 내역**: https://github.com/magjangin/GRC2/compare/$prevTag...$tag" } else { '' }
$notes = @"
$section

### 설치

``GRC2.dll``을 게임 폴더의 ``Mods\``에 넣으세요. MelonLoader $testedMelon 이 설치되어 있어야 합니다.

### 검증한 게임 버전

- Steam Build ``$testedBuild`` (Assembly-CSharp MVID ``$testedMvid``), Unity $testedUnity, MelonLoader $testedMelon
- $gameCheckNote
- 게임이 업데이트되면 시작 로그(``MelonLoader\Latest.log``)에 ``[호환성]`` 경고가 나옵니다. 그때는 새 빌드에 맞춘 릴리즈가 나왔는지 확인하세요.

### SHA256

- ``GRC2.dll``: ``$dllSha``
$compare
"@
$notesFile = Join-Path $dist "release-notes-$tag.md"
# Windows PowerShell 5.1의 Set-Content -Encoding utf8은 BOM을 붙입니다. BOM이 있으면 GitHub 릴리즈 본문 첫 줄의 '###'가
# 제목으로 인식되지 않으므로 BOM 없는 UTF-8로 씁니다.
[System.IO.File]::WriteAllText($notesFile, $notes, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "생성: $distDll"
Write-Host "생성: $notesFile"
# 지난 버전의 노트 초안은 GitHub 릴리즈에 이미 올라가 있어 dist에 쌓아 둘 이유가 없습니다(43차 감사 전 v0.9.10~v0.9.21의 12개가 쌓여 있었음).
Get-ChildItem $dist -Filter 'release-notes-v*.md' -File | Where-Object { $_.Name -ne "release-notes-$tag.md" } | Remove-Item -Force

# ── 배포(-Deploy) ──
# 예전에는 게시 뒤 손으로(또는 세션 스크립트로) Mods에 복사하고 해시를 비교했습니다. 게임이 켜져 있으면 복사가 실패하거나,
# 복사를 빠뜨려 게임이 옛 DLL로 도는 일이 있었습니다(R24).
function Invoke-Deploy {
    $mods = Join-Path $GamePath 'Mods'
    if (-not (Test-Path $mods)) { throw "Mods 폴더가 없습니다(MelonLoader 설치 확인): $mods" }
    $gamePrefix = $GamePath + [System.IO.Path]::DirectorySeparatorChar
    $running = @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
        $procPath = $null
        try { $procPath = $_.Path } catch { }
        $procPath -and $procPath.StartsWith($gamePrefix, [System.StringComparison]::OrdinalIgnoreCase)
    })
    if ($running.Count -gt 0) {
        throw "게임이 실행 중이라 배포하지 않습니다($($running[0].ProcessName), PID $($running[0].Id)). 게임을 끄고 -Deploy만 다시 실행하세요."
    }
    $target = Join-Path $mods 'GRC2.dll'
    Copy-Item $distDll $target -Force
    $targetSha = (Get-FileHash $target -Algorithm SHA256).Hash.ToLower()
    if ($targetSha -ne $dllSha) { throw "배포한 DLL 해시가 다릅니다: $targetSha (기대 $dllSha)" }
    $targetVer = (Get-Item $target).VersionInfo.FileVersion
    if ($targetVer -ne "$asmVer.0") { throw "배포한 DLL 파일 버전이 다릅니다: $targetVer (기대 $asmVer.0)" }
    Write-Host "배포 완료: $target ($targetVer, SHA256 $targetSha)"
}

if (-not $Publish) {
    if ($Deploy) { Invoke-Deploy }
    return
}

# ── 5. 게시 ──
# Windows PowerShell 5.1은 $ErrorActionPreference='Stop'일 때 네이티브 명령의 stderr 한 줄(git의 "From …", "To …" 진행 메시지)도
# 예외로 바꿉니다. git·gh는 정상 진행 메시지를 stderr로 쓰므로, 이 구간에서만 Continue로 두고 종료 코드로 판단합니다(2026-11-25).
function Invoke-Native([string]$What, [scriptblock]$Command) {
    $saved = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & $Command 2>&1 | ForEach-Object { Write-Host "  $_" } }
    finally { $ErrorActionPreference = $saved }
    if ($LASTEXITCODE -ne 0) { throw "$What 실패 (종료 코드 $LASTEXITCODE)" }
}

# 네이티브 명령이 성공(종료 코드 0)했는지만 봅니다. 출력은 버립니다.
function Test-NativeSucceeds([scriptblock]$Command) {
    $saved = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & $Command 2>&1 | Out-Null }
    finally { $ErrorActionPreference = $saved }
    return ($LASTEXITCODE -eq 0)
}

Invoke-Native 'git fetch' { git fetch origin main }
$branch = (git rev-parse --abbrev-ref HEAD).Trim()
if ($branch -ne 'main') { throw "main 브랜치에서 실행하세요 (현재 $branch)" }
if ((git rev-parse HEAD).Trim() -ne (git rev-parse origin/main).Trim()) { throw 'main이 origin/main과 다릅니다. pull/push 후 다시 실행하세요.' }
if (git status --porcelain --untracked-files=no) { throw '작업 트리가 깨끗하지 않습니다.' }
# 지난 실행이 태그를 푸시한 뒤 gh release create에서 멈췄으면(네트워크·인증) 다시 실행해도 "태그가 이미 있음"에서 막혔습니다.
# 태그가 지금 HEAD를 가리키고 GitHub 릴리스가 아직 없으면 태그 만들기만 건너뛰고 이어서 게시합니다(2026-12-09, 62차 감사, R38).
$resumeTag = $false
if (git tag --list $tag) {
    $tagCommit = (git rev-list -n 1 $tag).Trim()
    if ($tagCommit -ne (git rev-parse HEAD).Trim()) { throw "태그 $tag 가 다른 커밋($tagCommit)에 이미 있습니다. 버전을 먼저 올리세요." }
    if (Test-NativeSucceeds { gh release view $tag }) { throw "릴리스 $tag 가 이미 게시되어 있습니다. 버전을 먼저 올리세요." }
    $resumeTag = $true
    Write-Host "태그 $tag 가 HEAD에 이미 있고 릴리스는 없어, 태그 만들기를 건너뛰고 이어서 게시합니다."
}

if (-not $resumeTag) { Invoke-Native 'git tag' { git tag -a $tag -m "GRC2 $tag" } }
Invoke-Native 'git push (태그)' { git push origin $tag }
$remotes = @((git remote) -split "\r?\n" | Where-Object { $_ })
if ($remotes -contains 'local') {
    Invoke-Native 'git push (local 태그)' { git push local $tag }
}
Invoke-Native 'gh release create' { gh release create $tag $distDll --title "GRC2 $tag" --notes-file $notesFile }
Write-Host "게시 완료: $tag"
if ($Deploy) {
    Invoke-Deploy
} else {
    # 86~100차(v0.9.65~v0.9.79)는 게시만 되고 hwa 사본 Mods에는 v0.9.64가 남아 있었습니다(2026-12-12, 101차 감사에서 발견).
    # 게시만 하는 것이 의도일 수도 있으니 멈추지 않고, 배포 대상에 남은 버전을 눈에 띄게 알립니다.
    $deployedDll = Join-Path (Join-Path $GamePath 'Mods') 'GRC2.dll'
    $deployedVer = if (Test-Path $deployedDll) { (Get-Item $deployedDll).VersionInfo.FileVersion } else { '없음' }
    if ($deployedVer -ne "$asmVer.0") {
        Write-Warning "게시만 했습니다. 배포 대상 $deployedDll 은(는) $deployedVer 그대로입니다. 게임을 끄고 .\tools\release.ps1 -Deploy 로 배포하세요."
    }
}
