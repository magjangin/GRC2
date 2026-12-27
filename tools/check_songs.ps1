# 커스텀 곡 폴더(hwa)를 게임을 켜지 않고 점검합니다(2026-12-07, 45차 감사, T1).
# 곡을 넣고 게임을 켰다가 "노트가 점점 밀림"(BGM이 48kHz가 아님, 알려진_문제 B1)이나 "제목이 깨짐"(info.txt 인코딩, G2)을
# 플레이 중에야 알던 것을 미리 잡습니다. 모드가 고르는 파일(BGM은 C3 규칙, BMS·BGA·이미지는 이름순 첫 파일)을 같은 규칙으로 보여 줍니다.
# 설치된 모드 DLL이 있으면 차트도 모드의 파서·변환기로 읽어 노트 수와 모드가 로그에 남길 경고를 보여 줍니다(2026-12-12, 112차 감사, T2).
#
# 사용: powershell -NoProfile -ExecutionPolicy Bypass -File tools\check_songs.ps1 [-GamePath "다른 설치 경로"] [-ModDll "다른 GRC2.dll"]
#       -LibraryPath는 게임·MelonLoader DLL을 다른 설치본에서 읽을 때 씁니다(기본은 GamePath).
# 종료 코드: 0 = 문제 없음, 1 = 문제 있음(곡별 [문제] 줄), 2 = hwa 폴더 없음
param(
    [string]$GamePath = $(if ($env:GRC2_GAME_PATH) { $env:GRC2_GAME_PATH } else { 'H:\GUNVOLT RECORDS Cychronicle hwa' }),
    [string]$ModDll = '',
    [string]$LibraryPath = ''
)

$ErrorActionPreference = 'Stop'
$GamePath = $GamePath.Trim('"', "'").TrimEnd('\', '/')
$hwa = Join-Path $GamePath 'hwa'
if (-not (Test-Path $hwa)) { Write-Host "hwa 폴더 없음: $hwa"; exit 2 }

# 게임의 노트 시계(cBGMBeatManager)는 48000Hz를 전제로 합니다(GRC2/Helpers/NoteSampleTime.cs).
$noteSampleRate = 48000

function Read-Head([string]$path, [int]$count) {
    $stream = [System.IO.File]::OpenRead($path)
    try {
        $buffer = New-Object byte[] ([Math]::Min($count, [int]$stream.Length))
        $read = $stream.Read($buffer, 0, $buffer.Length)
        if ($read -lt $buffer.Length) { [Array]::Resize([ref]$buffer, [Math]::Max($read, 0)) }   # 잘라도 byte[] 유지(슬라이스는 object[])
        return ,$buffer
    } finally { $stream.Dispose() }
}

function Find-Bytes([byte[]]$data, [byte[]]$pattern) {
    for ($i = 0; $i -le $data.Length - $pattern.Length; $i++) {
        $match = $true
        for ($j = 0; $j -lt $pattern.Length; $j++) { if ($data[$i + $j] -ne $pattern[$j]) { $match = $false; break } }
        if ($match) { return $i }
    }
    return -1
}

# 오디오 파일 머리에서 샘플레이트를 읽습니다. 모르면 0.
# OGG Vorbis: 식별 헤더 "\x01vorbis" 뒤 버전(4)·채널(1) 다음 4바이트. WAV: "fmt " 청크의 12번째 바이트부터 4바이트.
# MP3: ID3v2 태그를 건너뛴 첫 프레임 헤더의 MPEG 버전·샘플레이트 비트.
function Get-AudioSampleRate([string]$path) {
    $ext = [System.IO.Path]::GetExtension($path).ToLowerInvariant()
    try {
        if ($ext -eq '.ogg') {
            $head = Read-Head $path 4096
            $at = Find-Bytes $head ([byte[]](0x01, 0x76, 0x6F, 0x72, 0x62, 0x69, 0x73))
            if ($at -lt 0 -or $at + 16 -gt $head.Length) { return 0 }
            return [BitConverter]::ToInt32($head, $at + 12)
        }
        if ($ext -eq '.wav') {
            $head = Read-Head $path 8192
            $at = Find-Bytes $head ([byte[]](0x66, 0x6D, 0x74, 0x20))
            if ($at -lt 0 -or $at + 16 -gt $head.Length) { return 0 }
            return [BitConverter]::ToInt32($head, $at + 12)
        }
        if ($ext -eq '.mp3') {
            $head = Read-Head $path 65536
            $start = 0
            if ($head.Length -ge 10 -and $head[0] -eq 0x49 -and $head[1] -eq 0x44 -and $head[2] -eq 0x33) {
                $start = 10 + (($head[6] -band 0x7F) * 2097152) + (($head[7] -band 0x7F) * 16384) + (($head[8] -band 0x7F) * 128) + ($head[9] -band 0x7F)
                if ($start + 4 -gt $head.Length) { $head = Read-Head $path ($start + 4096) }
            }
            for ($i = $start; $i -lt $head.Length - 3; $i++) {
                if ($head[$i] -ne 0xFF -or ($head[$i + 1] -band 0xE0) -ne 0xE0) { continue }
                $version = ($head[$i + 1] -shr 3) -band 0x03   # 3 = MPEG1, 2 = MPEG2, 0 = MPEG2.5, 1 = 예약
                $rateIndex = ($head[$i + 2] -shr 2) -band 0x03
                if ($version -eq 1 -or $rateIndex -eq 3) { continue }
                $base = @(44100, 48000, 32000)[$rateIndex]
                switch ($version) { 3 { return $base } 2 { return [int]($base / 2) } 0 { return [int]($base / 4) } }
            }
            return 0
        }
    } catch { return 0 }
    return 0
}

# 이름이 가장 앞선 파일. 모드는 StringComparer.OrdinalIgnoreCase로 비교하므로 문화권 정렬(Sort-Object 기본)이 아니라 서수 비교를 씁니다.
function Get-FirstByName($list) {
    $best = $null
    foreach ($f in @($list)) {
        if ($null -eq $best -or [string]::Compare($f.Name, $best.Name, [StringComparison]::OrdinalIgnoreCase) -lt 0) { $best = $f }
    }
    return $best
}

# 모드와 같은 BGM 선택 규칙(AlbumManager.ChooseBgmFile, C3): ogg > mp3 > 이름이 music/bgm/song으로 시작하는 wav, 같은 종류는 이름순 첫 파일.
function Select-Bgm([System.IO.FileInfo[]]$files) {
    $ogg = @($files | Where-Object { $_.Extension -ieq '.ogg' })
    if ($ogg.Count -gt 0) { return Get-FirstByName $ogg }
    $mp3 = @($files | Where-Object { $_.Extension -ieq '.mp3' })
    if ($mp3.Count -gt 0) { return Get-FirstByName $mp3 }
    $wav = @($files | Where-Object { $_.Extension -ieq '.wav' -and ($_.BaseName -match '^(?i)(music|bgm|song)') })
    if ($wav.Count -gt 0) { return Get-FirstByName $wav }
    return $null
}

function First-ByName([System.IO.FileInfo[]]$files, [string[]]$extensions) {
    return Get-FirstByName @($files | Where-Object { $extensions -contains $_.Extension.ToLowerInvariant() })
}

# 모드와 같은 곡 정보 파일 선택 규칙(AlbumManager.IsBetterInfoFile, G3): info.txt가 있으면 그것, 없으면 이름순 첫 txt.
function Select-InfoText([System.IO.FileInfo[]]$files) {
    $all = @($files | Where-Object { $_.Extension -ieq '.txt' })
    $info = @($all | Where-Object { $_.Name -ieq 'info.txt' })
    if ($info.Count -gt 0) { return $info[0] }
    return Get-FirstByName $all
}

# 모드는 Texture2D.LoadImage로 읽어 확장자가 아니라 내용으로 PNG/JPG를 가립니다. 둘 다 아니면 커스텀 아트워크가 나오지 않습니다
# (모드는 처음 한 번 경고하고 파일을 고칠 때까지 다시 읽지 않음, R36). 머리 8바이트만 봅니다(2026-12-09, 62차 감사, R38).
function Test-ImageSignature([string]$path) {
    try { $head = Read-Head $path 8 } catch { return $false }
    if ($head.Length -ge 8 -and $head[0] -eq 0x89 -and $head[1] -eq 0x50 -and $head[2] -eq 0x4E -and $head[3] -eq 0x47) { return $true }
    if ($head.Length -ge 3 -and $head[0] -eq 0xFF -and $head[1] -eq 0xD8 -and $head[2] -eq 0xFF) { return $true }
    return $false
}

$strictUtf8 = New-Object System.Text.UTF8Encoding($false, $true)
function Test-Utf8Text([byte[]]$bytes) {
    if ($bytes.Length -ge 2 -and (($bytes[0] -eq 0xFF -and $bytes[1] -eq 0xFE) -or ($bytes[0] -eq 0xFE -and $bytes[1] -eq 0xFF))) { return $true }
    $offset = if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { 3 } else { 0 }
    try { [void]$strictUtf8.GetString($bytes, $offset, $bytes.Length - $offset); return $true } catch { return $false }
}

# UTF-8이 아닌 txt를 모드가 어떻게 읽는지(CP949·Shift-JIS 자동 판별, 2026-12-12 105차 감사, G2). 판정을 옮겨 적지 않고 모드 소스를 그대로 컴파일해 씁니다.
# 컴파일에 1초쯤 걸려 그런 파일이 있을 때만 합니다.
function Read-LegacyText([byte[]]$bytes) {
    # 차트 점검이 불러온 모드 DLL에도 같은 이름의 형식이 있어(버전이 다를 수 있음) 여기서 컴파일한 것을 변수로 잡아 둡니다.
    if (-not $script:textDecoder) {
        $script:textDecoder = @(Add-Type -Path (Join-Path $PSScriptRoot '..\GRC2\Helpers\TextFileDecoder.cs') -PassThru | Where-Object { $_.Name -eq 'TextFileDecoder' })[0]
    }
    $encodingName = ''
    $text = $script:textDecoder::DecodeWithName($bytes, [ref]$encodingName)
    $firstLine = @($text -split "\r\n|\r|\n" | Where-Object { $_.Trim() })[0]
    return @{ Readable = $script:textDecoder::IsReadable($encodingName); Encoding = $encodingName; FirstLine = "$firstLine".Trim() }
}

# 차트를 모드 DLL로 읽는 점검기. 못 만들면 이유만 남기고 나머지 점검은 그대로 합니다.
$chartCheck = $null
$chartSkip = ''
if (-not $ModDll) { $ModDll = Join-Path $GamePath 'Mods\GRC2.dll' }
if (-not $LibraryPath) { $LibraryPath = $GamePath }
$libraries = @((Join-Path $LibraryPath 'MelonLoader\net35'), (Join-Path $LibraryPath 'GUNVOLT_RECORDS_Cychronicle_Data\Managed'))
$missing = @(@($ModDll) + $libraries | Where-Object { -not (Test-Path $_) })
Add-Type -TypeDefinition ([System.IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ChartCheck.cs'), [System.Text.Encoding]::UTF8))
if ($missing.Count -gt 0) {
    $chartSkip = "없음: $($missing[0])"
} else {
    try {
        $chartCheck = New-Object GRC2.Tools.ChartCheck -ArgumentList $ModDll, ([string[]]$libraries)
    } catch {
        $chartSkip = $_.Exception.GetBaseException().Message
    }
}

$folders = @(Get-ChildItem $hwa -Directory | Where-Object { $_.Name -ine 'fonts' })
[array]::Sort($folders, [Comparison[System.IO.DirectoryInfo]]{ param($a, $b) [string]::Compare($a.Name, $b.Name, [StringComparison]::OrdinalIgnoreCase) })
$albums = @($folders | ForEach-Object { @{ Label = $_.Name; Dir = $_ } })
$albums += @{ Label = '(hwa 루트)'; Dir = (Get-Item $hwa) }

function Format-Time([double]$seconds) {
    $whole = [int][Math]::Floor($seconds)
    return "$([int][Math]::Floor($whole / 60)):$(($whole % 60).ToString('00'))"
}

# 모드가 곡 파일로 치는 확장자(AlbumManager의 BMS·이미지·BGA·오디오 확장자와 .txt).
$songExtensions = @('.bms', '.bme', '.bml', '.png', '.jpg', '.jpeg', '.mp4', '.ogg', '.mp3', '.wav', '.txt')

# 곡 파일로 흔히 쓰이지만 모드가 읽지 않는 형식(AlbumManager.UnsupportedSongFileKinds와 같은 목록, 129차 G7).
$unsupportedKinds = @{ '.bmson' = '차트'; '.pms' = '차트'; '.flac' = 'BGM'; '.m4a' = 'BGM'; '.aac' = 'BGM'; '.opus' = 'BGM'; '.wma' = 'BGM';
    '.webm' = 'BGA'; '.avi' = 'BGA'; '.mov' = 'BGA'; '.wmv' = 'BGA'; '.mkv' = 'BGA'; '.m4v' = 'BGA'; '.bmp' = '아트워크'; '.webp' = '아트워크'; '.gif' = '아트워크' }
$unsupportedAdvice = @{ '차트' = 'BMS(.bms/.bme/.bml)로 변환하세요'; 'BGM' = '48kHz .ogg로 변환하세요'; 'BGA' = 'H.264 .mp4로 변환하세요'; '아트워크' = '.png나 .jpg로 저장하세요' }

# 읽을 수 있는 같은 종류가 없는 종류마다 "종류 파일(권하는 형식)" 하나(AlbumManager.DescribeUnsupportedFiles와 같은 규칙).
function Get-UnsupportedNotes([System.IO.FileInfo[]]$files, [hashtable]$has) {
    $result = New-Object System.Collections.Generic.List[string]
    [System.IO.FileInfo[]]$candidates = @($files | Where-Object { $unsupportedKinds.ContainsKey($_.Extension.ToLowerInvariant()) })
    if ($candidates.Count -eq 0) { return ,$result }
    [array]::Sort($candidates, [Comparison[System.IO.FileInfo]]{ param($a, $b) [string]::Compare($a.Name, $b.Name, [StringComparison]::OrdinalIgnoreCase) })
    $seen = @{}
    foreach ($f in $candidates) {
        $kind = $unsupportedKinds[$f.Extension.ToLowerInvariant()]
        if ($seen.ContainsKey($kind)) { continue }
        $seen[$kind] = $true
        if (-not $has[$kind]) { $result.Add("$kind $($f.Name)($($unsupportedAdvice[$kind]))") }
    }
    return ,$result
}

$songCount = 0
$problemCount = 0
foreach ($album in $albums) {
    # macOS 부속 파일(._이름)은 모드도 곡 파일로 치지 않음(AlbumManager.IsMacSidecarFile).
    $files = @(Get-ChildItem $album.Dir.FullName -File | Where-Object { -not $_.Name.StartsWith('._') })
    $bms = First-ByName $files @('.bms', '.bme', '.bml')
    $bga = First-ByName $files @('.mp4')
    $image = First-ByName $files @('.png', '.jpg', '.jpeg')
    $txt = Select-InfoText $files
    $bgm = Select-Bgm $files
    $rate = 0
    $audio = First-ByName $files @('.ogg', '.mp3', '.wav')
    if (-not ($bms -or $bga -or $image -or $txt -or $audio)) {
        # 모드도 곡으로 치지 않음(HasAlbumContent: 키음 wav만 있어도 곡). 곡 파일이 한 겹 아래 폴더에 있으면 알립니다
        # (zip을 풀 때 폴더가 한 겹 더 생긴 "곡\곡\hwa2.bms", 모드의 AlbumManager.FindNestedSongFolder와 같은 규칙, 128차 G6).
        if ($album.Label -ne '(hwa 루트)') {
            $inner = Get-FirstByName @(Get-ChildItem $album.Dir.FullName -Directory | Where-Object {
                @(Get-ChildItem $_.FullName -File | Where-Object { -not $_.Name.StartsWith('._') -and $songExtensions -contains $_.Extension.ToLowerInvariant() }).Count -gt 0 })
            if ($inner) {
                $songCount++
                $problemCount++
                Write-Host "[문제] $($album.Label): 곡 파일이 없고 그 안의 '$($inner.Name)' 폴더에 있어 모드가 이 곡을 읽지 않습니다"
                Write-Host "       - '$($inner.Name)' 안의 파일을 '$($album.Label)'(으)로 한 단계 올려 주세요(zip을 풀 때 폴더가 한 겹 더 생긴 경우, G6)."
            } else {
                $unsupported = Get-UnsupportedNotes $files @{}
                if ($unsupported.Count -gt 0) {
                    $songCount++
                    $problemCount++
                    Write-Host "[문제] $($album.Label): 모드가 읽지 않는 형식만 있어 곡 목록에 나오지 않습니다"
                    foreach ($u in $unsupported) { Write-Host "       - $u (G7)" }
                }
            }
        }
        continue
    }
    $songCount++

    $problems = New-Object System.Collections.Generic.List[string]
    $notes = New-Object System.Collections.Generic.List[string]
    foreach ($u in (Get-UnsupportedNotes $files @{ '차트' = [bool]$bms; 'BGM' = [bool]$bgm; 'BGA' = [bool]$bga; '아트워크' = [bool]$image })) {
        $problems.Add("$u - 모드가 읽지 않는 형식이라 템플릿 곡의 것이 대신 나옵니다(G7)")
    }
    $chartText = ''
    $lastNote = 0
    $bgmSeconds = 0
    if (-not $bms) {
        $notes.Add('BMS 없음 - 템플릿 곡의 원본 차트가 나옵니다')
    } elseif ($chartCheck) {
        try {
            $chartCheck.Run($bms.FullName)
            if ($chartCheck.NoteCount -lt 0) {
                $detail = @($chartCheck.Errors | Select-Object -First 8) -join ' / '
                $problems.Add("차트 $($bms.Name)을(를) 게임에 넣을 수 없어 템플릿 곡의 차트가 나옵니다: $detail")
            } elseif ($chartCheck.NoteCount -eq 0) {
                $problems.Add("차트 $($bms.Name)에 노트가 없습니다 - 노트는 채널 16·11·12(왼쪽)와 14·15·18(오른쪽)에 찍습니다.")
            } else {
                $lastNote = $chartCheck.LastSeconds
                $chartText = " 노트 $($chartCheck.NoteCount)개(마지막 $(Format-Time $lastNote))"
            }
            foreach ($w in $chartCheck.Warnings) { $notes.Add("차트: $w") }
        } catch {
            $notes.Add("차트 $($bms.Name)을(를) 점검하지 못함: $($_.Exception.GetBaseException().Message)")
        }
    }
    if ($bgm) {
        $rate = Get-AudioSampleRate $bgm.FullName
        if ($rate -eq 0) {
            $notes.Add("BGM $($bgm.Name) 샘플레이트를 읽지 못함(손상·지원하지 않는 형식?)")
        } elseif ($rate -ne $noteSampleRate) {
            # NoteSampleTime.DriftPercent와 같은 식·반올림(양수 = 늦게).
            $drift = [Math]::Round(($noteSampleRate / $rate - 1) * 100, 1, [MidpointRounding]::AwayFromZero)
            $amount = [Math]::Abs($drift).ToString('0.0', [Globalization.CultureInfo]::InvariantCulture)
            $direction = if ($drift -gt 0) { '늦게' } else { '일찍' }
            $problems.Add("BGM $($bgm.Name)이(가) ${rate}Hz - 노트가 약 ${amount}% ${direction} 와 곡 뒤로 갈수록 어긋납니다. 48000Hz로 다시 저장하세요(B1).")
        }
        # 길이는 OGG·WAV만 압니다. 모드는 곡이 끝나면 플레이를 끝내므로 그 뒤의 노트는 칠 수 없습니다(BgmFinishTimePolicy.LastNoteBeyondAudio).
        $bgmSeconds = [GRC2.Tools.MediaInfo]::AudioSeconds($bgm.FullName)
        if ($bgmSeconds -gt 0 -and $lastNote -gt $bgmSeconds) {
            $notes.Add("마지막 노트($(Format-Time $lastNote))가 BGM 끝($(Format-Time $bgmSeconds))보다 늦습니다 - 곡이 먼저 끝나 뒤쪽 노트를 칠 수 없습니다. 차트의 BPM이나 BGM 파일을 확인하세요(T3)")
        }
    } else {
        $notes.Add('BGM 없음(ogg·mp3, 또는 music/bgm/song으로 시작하는 wav) - 템플릿 곡의 원본 BGM이 나옵니다')
    }
    if ($bga) {
        # 게임(Unity VideoPlayer)은 Windows의 영상 디코더를 씁니다. H.264 8비트 4:2:0은 어디서나 되고, H.265는 HEVC 확장이 있어야 합니다.
        $codec = [GRC2.Tools.MediaInfo]::VideoCodec($bga.FullName)
        if ($codec -eq '') {
            $notes.Add("BGA $($bga.Name)에서 영상 정보를 읽지 못함(저장이 끝나지 않았거나 손상된 파일?) - 배경 영상이 안 나올 수 있습니다(T3)")
        } elseif ($codec -eq 'hvc1' -or $codec -eq 'hev1') {
            $notes.Add("BGA $($bga.Name)이(가) H.265(HEVC)입니다 - Windows에 HEVC 확장이 없는 PC에서는 배경 영상이 안 나옵니다. H.264로 변환하세요(T3)")
        } elseif ($codec -like 'avc?/*') {
            $notes.Add("BGA $($bga.Name)이(가) 10비트 또는 4:2:2·4:4:4 H.264입니다 - Windows 기본 디코더가 읽지 못해 배경 영상이 안 나올 수 있습니다. 8비트 4:2:0(yuv420p)으로 변환하세요(T3)")
        } elseif ($codec -notlike 'avc?') {
            $notes.Add("BGA $($bga.Name)의 영상 코덱이 ${codec}입니다 - H.264가 아니면 배경 영상이 안 나올 수 있습니다. H.264로 변환하세요(T3)")
        }
    }
    if ($image -and -not (Test-ImageSignature $image.FullName)) {
        $notes.Add("이미지 $($image.Name)이(가) PNG/JPG가 아닙니다(깨졌거나 다른 형식) - 커스텀 아트워크 대신 템플릿 곡의 그림이 나옵니다(R36)")
    }
    $txtCount = @($files | Where-Object { $_.Extension -ieq '.txt' }).Count
    if ($txtCount -gt 1 -and $txt.Name -ine 'info.txt') {
        $notes.Add("txt가 ${txtCount}개인데 info.txt가 없어 이름순 첫 파일 $($txt.Name)을(를) 곡 정보로 씁니다 - 곡 정보 파일 이름을 info.txt로 바꾸세요(G3)")
    }
    $infoText = ''
    if ($txt -and $chartCheck) {
        try {
            $chartCheck.RunSongInfo($txt.FullName)
            $infoText = "($($chartCheck.SongSummary))"
            foreach ($w in $chartCheck.Warnings) { $notes.Add("$($txt.Name): $w") }
        } catch {
            $notes.Add("$($txt.Name)을(를) 점검하지 못함: $($_.Exception.GetBaseException().Message)")
        }
    }
    if ($txt) {
        $textBytes = [System.IO.File]::ReadAllBytes($txt.FullName)
        if (-not (Test-Utf8Text $textBytes)) {
            $legacy = Read-LegacyText $textBytes
            if ($legacy.Readable) {
                $notes.Add("$($txt.Name)은(는) UTF-8이 아니라 $($legacy.Encoding)로 읽습니다(첫 줄: $($legacy.FirstLine)). 글자가 이상하면 메모장에서 인코딩 UTF-8로 다시 저장하세요(G2)")
            } else {
                $problems.Add("$($txt.Name)의 글자가 깨져 있습니다(UTF-8·CP949·Shift-JIS 모두 아님) - 제목·작곡가가 깨집니다. 메모장에서 인코딩 UTF-8로 다시 저장하세요(G2).")
            }
        }
    }

    $chosen = @()
    if ($bms) { $chosen += "BMS $($bms.Name)$chartText" }
    if ($bgm) { $chosen += "BGM $($bgm.Name)$(if ($rate) { " ${rate}Hz" })$(if ($bgmSeconds -gt 0) { " $(Format-Time $bgmSeconds)" })" }
    if ($bga) { $chosen += "BGA $($bga.Name)" }
    if ($image) { $chosen += "이미지 $($image.Name)" }
    if ($txt) { $chosen += "정보 $($txt.Name)$infoText" }
    $tag = if ($problems.Count -gt 0) { '[문제]' } else { '[정상]' }
    Write-Host "$tag $($album.Label): $($chosen -join ', ')"
    foreach ($p in $problems) { Write-Host "       - $p" }
    foreach ($n in $notes) { Write-Host "       · $n" }
    $problemCount += $problems.Count
}

if ($chartSkip) { Write-Host "차트·곡 정보의 내용은 점검하지 않았습니다($chartSkip)" }
Write-Host "곡 ${songCount}개, 문제 ${problemCount}건 ($hwa)"
if ($problemCount -gt 0) { exit 1 }
exit 0
