@echo off
setlocal enabledelayedexpansion

echo.
echo ========================================
echo.
echo GRC2 Test Script
echo.
echo ========================================
echo.

set "SOLUTION_FILE=GRC2.sln"
set "SCRIPT_DIR=%~dp0"
set "SOLUTION_PATH=!SCRIPT_DIR!!SOLUTION_FILE!"

where dotnet >nul 2>&1
if errorlevel 1 (
    echo [ERROR] dotnet CLI not found in PATH.
    echo [INFO] Install .NET SDK and retry.
    echo [INFO] Closing automatically in 60 seconds...
    call :Wait60Seconds
    exit /b 1
)

if defined GRC2_GAME_PATH (
    echo [INFO] Using GRC2_GAME_PATH: !GRC2_GAME_PATH!
)
echo [INFO] Checking installed game build against tested build...
powershell -NoProfile -ExecutionPolicy Bypass -File "!SCRIPT_DIR!tools\check_game_version.ps1"
if errorlevel 1 (
    echo [WARN] Installed game differs from the tested build. Failing GameCompatibilityTests below show what broke.
)
echo.

echo [INFO] Restoring test dependencies...
dotnet restore "!SOLUTION_PATH!" -v minimal
if errorlevel 1 (
    echo [ERROR] dotnet restore failed
    echo [INFO] Closing automatically in 60 seconds...
    call :Wait60Seconds
    exit /b 1
)

echo [INFO] Running unit tests (GRC2.Tests)...
dotnet test "!SOLUTION_PATH!" -c Debug -v minimal
if errorlevel 1 (
    echo.
    echo ========================================
    echo [ERROR] Unit tests failed
    echo ========================================
    echo [INFO] Closing automatically in 60 seconds...
    call :Wait60Seconds
    exit /b 1
)

echo.
echo ========================================
echo [SUCCESS] Unit tests passed
echo ========================================
echo.
echo [INFO] Closing automatically in 60 seconds...
call :Wait60Seconds
exit /b 0

:Wait60Seconds
where powershell >nul 2>&1
if not errorlevel 1 (
    powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Sleep -Seconds 60" >nul 2>&1
    goto :eof
)

ping 127.0.0.1 -n 61 >nul
goto :eof
