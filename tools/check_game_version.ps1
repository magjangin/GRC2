# 설치된 게임이 모드가 검증한 기준 빌드와 같은지 게임을 켜지 않고 확인합니다.
# 기준 값은 GRC2/Core/GameCompatibility.cs의 TestedBuildId / TestedAssemblyMvid에서 읽습니다(문서와 값이 어긋나지 않게).
#
# 사용: powershell -ExecutionPolicy Bypass -File tools\check_game_version.ps1 [-GamePath "다른 설치 경로"]
# 종료 코드: 0 = 기준 빌드와 같음, 1 = 다름(업데이트 대응 가이드 2단계로), 2 = 파일을 찾지 못함
#
# 기본 대상은 바탕화면 바로가기가 실행하는 독립 사본(H:\GUNVOLT RECORDS Cychronicle hwa, 2026-11-24)입니다. 사본은 스팀이 업데이트하지 않으므로,
# 스팀 설치본(-SteamPath)의 Build ID도 참고로 보여 줍니다. 스팀판이 업데이트되면 여기서 알 수 있고, 사본은 그대로라 종료 코드에는 넣지 않습니다.
param(
    [string]$GamePath = $(if ($env:GRC2_GAME_PATH) { $env:GRC2_GAME_PATH } else { 'H:\GUNVOLT RECORDS Cychronicle hwa' }),
    [string]$SteamPath = 'H:\steam\steamapps\common\GUNVOLT RECORDS Cychronicle'
)

$ErrorActionPreference = 'Stop'
$GamePath = $GamePath.Trim('"', "'").TrimEnd('\', '/')
$SteamPath = $SteamPath.Trim('"', "'").TrimEnd('\', '/')
$repoRoot = Split-Path -Parent $PSScriptRoot
$compatSource = Join-Path $repoRoot 'GRC2\Core\GameCompatibility.cs'
$assemblyPath = Join-Path $GamePath 'GUNVOLT_RECORDS_Cychronicle_Data\Managed\Assembly-CSharp.dll'

# steamapps\common\<게임> 아래일 때만 .acf가 있습니다. 사본(H:\GUNVOLT RECORDS Cychronicle hwa)은 두 단계 위가 없어 Join-Path가 실패하므로 먼저 확인합니다.
function Get-AcfPath([string]$installPath) {
    $common = Split-Path -Parent $installPath
    if (-not $common) { return $null }
    $steamApps = Split-Path -Parent $common
    if (-not $steamApps) { return $null }
    return Join-Path $steamApps 'appmanifest_2585040.acf'
}
$acfPath = Get-AcfPath $GamePath

if (-not (Test-Path $compatSource)) { Write-Host "GameCompatibility.cs 없음: $compatSource"; exit 2 }
$source = Get-Content -Raw -Encoding UTF8 $compatSource
$testedBuild = [regex]::Match($source, 'TestedBuildId\s*=\s*"([0-9]+)"').Groups[1].Value
$testedMvid = [regex]::Match($source, 'TestedAssemblyMvid\s*=\s*"([0-9a-fA-F-]+)"').Groups[1].Value
$testedMelon = [regex]::Match($source, 'TestedMelonLoaderVersion\s*=\s*"([0-9.]+)"').Groups[1].Value
$testedUnity = [regex]::Match($source, 'TestedUnityVersion\s*=\s*"([^"]+)"').Groups[1].Value

if ([string]::IsNullOrWhiteSpace($testedBuild) -or
    [string]::IsNullOrWhiteSpace($testedMvid) -or
    [string]::IsNullOrWhiteSpace($testedMelon) -or
    [string]::IsNullOrWhiteSpace($testedUnity)) {
    Write-Host "GameCompatibility.cs에서 기준 빌드 상수(TestedBuildId/Mvid/Melon/Unity) 중 일부를 읽지 못했습니다."
    exit 2
}

$ok = $true

if ($acfPath -and (Test-Path $acfPath)) {
    $acf = Get-Content -Raw $acfPath
    $build = [regex]::Match($acf, '"buildid"\s+"([0-9]+)"', 'IgnoreCase').Groups[1].Value
    $autoUpdate = [regex]::Match($acf, '"AutoUpdateBehavior"\s+"([0-9]+)"', 'IgnoreCase').Groups[1].Value
    $readOnly = (Get-Item $acfPath).IsReadOnly
    if ($build -eq $testedBuild) {
        Write-Host "[같음] Steam Build ID $build"
    } else {
        Write-Host "[다름] Steam Build ID $build (검증 $testedBuild)"
        $ok = $false
    }
    Write-Host "       AutoUpdateBehavior=$autoUpdate, .acf 읽기 전용=$readOnly"
} else {
    Write-Host "[건너뜀] .acf 없음(독립 사본이거나 비 Steam 설치): $GamePath"
    # 사본을 점검할 때는 스팀 설치본이 업데이트됐는지만 참고로 알립니다(사본 버전에는 영향 없음).
    $steamAcf = Get-AcfPath $SteamPath
    if ($steamAcf -and (Test-Path $steamAcf)) {
        $steamBuild = [regex]::Match((Get-Content -Raw $steamAcf), '"buildid"\s+"([0-9]+)"', 'IgnoreCase').Groups[1].Value
        if ($steamBuild -eq $testedBuild) {
            Write-Host "[참고] 스팀 설치본 Build ID $steamBuild - 검증 빌드와 같음"
        } else {
            Write-Host "[참고] 스팀 설치본이 Build ID ${steamBuild}로 업데이트됨(검증 $testedBuild). 사본은 그대로입니다. 새 빌드에 맞추려면 업데이트_대응_가이드.md를 따르세요."
        }
    }
}

if (-not (Test-Path $assemblyPath)) { Write-Host "Assembly-CSharp.dll 없음: $assemblyPath"; exit 2 }
# ReflectionOnly로 읽어 게임 코드를 실행하지 않습니다. 별도 프로세스라 파일 잠금도 남지 않습니다.
$mvid = [Reflection.Assembly]::ReflectionOnlyLoadFrom($assemblyPath).ManifestModule.ModuleVersionId.ToString()
if ($mvid -ieq $testedMvid) {
    Write-Host "[같음] Assembly-CSharp MVID $mvid"
} else {
    Write-Host "[다름] Assembly-CSharp MVID $mvid (검증 $testedMvid)"
    $ok = $false
}

# 게임 파일이 그대로여도 MelonLoader나 Unity 엔진이 바뀌면 훅·TMP·영상 동작이 달라질 수 있습니다(2026-11-24).
$melonDll = Join-Path $GamePath 'MelonLoader\net35\MelonLoader.dll'
if (Test-Path $melonDll) {
    $melon = ((Get-Item $melonDll).VersionInfo.ProductVersion -split '\+')[0]
    if ($melon -eq $testedMelon) {
        Write-Host "[같음] MelonLoader $melon"
    } else {
        Write-Host "[다름] MelonLoader $melon (검증 $testedMelon)"
        $ok = $false
    }
} else {
    Write-Host "[건너뜀] MelonLoader.dll 없음: $melonDll"
}

$unityPlayer = Join-Path $GamePath 'UnityPlayer.dll'
if (Test-Path $unityPlayer) {
    $unity = ((Get-Item $unityPlayer).VersionInfo.ProductVersion -split ' ')[0]
    if ($unity -eq $testedUnity) {
        Write-Host "[같음] Unity $unity"
    } else {
        Write-Host "[다름] Unity $unity (검증 $testedUnity)"
        $ok = $false
    }
} else {
    Write-Host "[건너뜀] UnityPlayer.dll 없음: $unityPlayer"
}

# Mods 폴더 상태(2026-12-06, 25차 감사): 참고 정보라 종료 코드에는 넣지 않습니다.
# - 배포된 GRC2.dll 버전이 저장소 AssemblyInfo와 다르면 빌드·배포를 빠뜨린 것일 수 있습니다(스팀 설치본은 v0.7.1에 멈춰 있음).
# - 인게임 UI 조사용 UnityInfoBridge 같은 DLL은 확인이 끝나면 빼야 하는데(docs/handover/session-notes.md), 남아 있어도 알려 주는 곳이 없었습니다.
# - (2026-12-12, 101차 감사) 배포 대상의 DLL이 이미 게시된 최신 태그보다 옛 버전이면 [주의]로 올립니다. 86~100차(v0.9.65~v0.9.79)는
#   GitHub에 게시만 되고 hwa 사본 Mods에는 v0.9.64가 남아 있었는데, 이 스크립트가 "[참고] 빌드·배포 전이면 정상"으로만 보여 아무도 몰랐습니다.
function Get-LatestReleasedVersion {
    $saved = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { $tag = ((git -C $repoRoot describe --tags --abbrev=0 2>$null) | Out-String).Trim() }
    catch { $tag = '' }
    finally { $ErrorActionPreference = $saved }
    $m = [regex]::Match($tag, '^v([0-9]+\.[0-9]+\.[0-9]+)$')
    if ($m.Success) { return $m.Groups[1].Value }
    return ''
}

function Show-ModsState([string]$label, [string]$installPath, [string]$repoVersion, [string]$releasedVersion = '') {
    $mods = Join-Path $installPath 'Mods'
    if (-not (Test-Path $mods)) { Write-Host "[건너뜀] $label Mods 폴더 없음: $mods"; return }
    $dll = Join-Path $mods 'GRC2.dll'
    if (Test-Path $dll) {
        $deployed = ((Get-Item $dll).VersionInfo.FileVersion -split '\.')[0..2] -join '.'
        if ($repoVersion -and $deployed -eq $repoVersion) {
            Write-Host "[같음] $label Mods\GRC2.dll $deployed (저장소 $repoVersion)"
        } elseif ($releasedVersion -and ([version]$deployed -lt [version]$releasedVersion)) {
            Write-Host "[주의] $label Mods\GRC2.dll $deployed - 이미 게시된 v$releasedVersion 보다 옛 버전입니다(저장소 $repoVersion). 게시만 하고 배포를 빠뜨렸을 수 있습니다: 게임을 끄고 .\tools\release.ps1 -Deploy"
        } else {
            Write-Host "[참고] $label Mods\GRC2.dll $deployed (저장소 $repoVersion). 빌드·배포 전이면 정상입니다."
        }
    } else {
        Write-Host "[참고] $label Mods\GRC2.dll 없음"
    }
    $others = @(Get-ChildItem $mods -Filter '*.dll' -File | Where-Object { $_.Name -ine 'GRC2.dll' } | ForEach-Object { $_.Name })
    if ($others.Count -gt 0) {
        Write-Host "[주의] $label Mods에 GRC2.dll 말고 다른 DLL이 있습니다: $($others -join ', '). 조사용 도구(UnityInfoBridge 등)라면 확인 뒤 빼 두세요."
    }
}
$asmInfo = Join-Path $repoRoot 'GRC2\Properties\AssemblyInfo.cs'
$repoVersion = if (Test-Path $asmInfo) { [regex]::Match((Get-Content -Raw -Encoding UTF8 $asmInfo), 'AssemblyVersion\("([0-9]+\.[0-9]+\.[0-9]+)').Groups[1].Value } else { '' }
# 스팀 설치본은 일부러 v0.7.1에 두므로(배포 대상이 아님) 게시 태그와 비교하는 것은 배포 대상뿐입니다.
Show-ModsState '대상' $GamePath $repoVersion (Get-LatestReleasedVersion)
if ($SteamPath -and ($SteamPath -ine $GamePath) -and (Test-Path $SteamPath)) {
    Show-ModsState '스팀 설치본' $SteamPath $repoVersion
}

# 마지막 게임 실행의 시작 점검 결과(2026-12-07, 42차 감사, R27): 모드가 시작할 때 UserData\GRC2\compat_report.txt에 남깁니다.
# 게임을 켜지 않고도 "마지막으로 켰을 때 [호환성] 점검이 통과했는지"를 볼 수 있습니다. 참고 정보라 종료 코드에는 넣지 않습니다.
function Show-LastStartupReport([string]$installPath) {
    $report = Join-Path $installPath 'UserData\GRC2\compat_report.txt'
    if (-not (Test-Path $report)) {
        Write-Host "[참고] 마지막 게임 실행의 점검 보고서 없음(v0.9.21 이상으로 아직 게임을 켜지 않음): $report"
        return
    }
    $text = Get-Content -Raw -Encoding UTF8 $report
    function Get-ReportValue([string]$key) { return [regex]::Match($text, '(?m)^' + [regex]::Escape($key) + '=([^\r\n]*)').Groups[1].Value }
    # 보고서 절([문제]·[실행 중])의 앞 5줄을 보여 주고, 더 있으면 "외 n건"을 붙입니다(예전에는 6번째부터 말없이 잘림, 2026-12-09, 65차 감사, R41).
    function Show-ReportSection([string]$name) {
        $all = @(([regex]::Match($text, '(?ms)^\[' + [regex]::Escape($name) + '\]\r?\n(.*?)(?:\r?\n\r?\n|\z)').Groups[1].Value -split "\r?\n") | Where-Object { $_ })
        foreach ($line in ($all | Select-Object -First 5)) { Write-Host "       $line" }
        if ($all.Count -gt 5) { Write-Host "       … 외 $($all.Count - 5)건(전체: $report)" }
    }
    $time = Get-ReportValue 'time'
    $mod = Get-ReportValue 'mod'
    $problems = Get-ReportValue 'problems'
    $patched = Get-ReportValue 'patched_methods'
    $expected = Get-ReportValue 'expected_patched_methods'
    if ($problems -eq '0') {
        Write-Host "[참고] 마지막 게임 실행($time, 모드 $mod): 시작 점검 통과, 패치된 게임 메서드 ${patched}개(기대 ${expected}개)"
    } else {
        Write-Host "[주의] 마지막 게임 실행($time, 모드 $mod): 시작 점검 문제 ${problems}건, 패치된 게임 메서드 ${patched}개(기대 ${expected}개). 목록: $report"
        Show-ReportSection '문제'
    }
    # 플레이 중에야 드러나는 호환성 저하(필드를 처음 쓸 때 실패, BGM 매니저 대체 경로 등, 44차 감사 R28). v0.9.21 보고서에는 이 줄이 없습니다.
    $runtime = Get-ReportValue 'runtime_issues'
    if ($runtime -and $runtime -ne '0') {
        Write-Host "[주의] 같은 실행의 플레이 중 호환성 경고 ${runtime}건:"
        Show-ReportSection '실행 중'
        # 항목마다 뜻과 고칠 곳은 가이드의 표에 있습니다(63차 감사, R39). 문구 앞부분으로 찾습니다.
        Write-Host "       뜻·고칠 곳: GRC 리드미\maintenance\업데이트_대응_가이드.md '보고서 [실행 중] 항목 표'"
    }
}
Show-LastStartupReport $GamePath

if ($ok) {
    Write-Host '기준 빌드와 같습니다.'
    exit 0
}

Write-Host '기준 빌드와 다릅니다. GRC 리드미\maintenance\업데이트_대응_가이드.md 2단계(dotnet test)부터 진행하세요.'
exit 1
