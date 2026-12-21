@echo off
setlocal EnableExtensions
cd /d "%~dp0"

set "CSPROJ=src\AionDps.Gui\AionDps.Gui.csproj"
set "REPO=https://github.com/Valadares02/Vala-dps-Releases"

for /f "usebackq delims=" %%V in (`powershell -NoProfile -Command "$m = Select-String -Path '%CSPROJ%' -Pattern '<Version>([^<]+)</Version>' | Select-Object -First 1; if ($m) { $m.Matches[0].Groups[1].Value }"`) do set "CUR_VER=%%V"

if not defined CUR_VER (
    echo ERROR: Could not read current version from %CSPROJ%.
    pause
    exit /b 1
)

echo ==============================================
echo   Vala DPS - Release Publisher
echo ==============================================
echo Current version: %CUR_VER%
echo.
set "NEW_VER="
set /p "NEW_VER=New version (e.g. 1.0.4, Enter to keep %CUR_VER%): "
if not defined NEW_VER set "NEW_VER=%CUR_VER%"

powershell -NoProfile -Command "if ('%NEW_VER%' -notmatch '^\d+\.\d+\.\d+$') { exit 1 }"
if errorlevel 1 (
    echo ERROR: Invalid version '%NEW_VER%'. Expected format X.Y.Z ^(e.g. 1.0.4^).
    pause
    exit /b 1
)

set "OUT_DIR=releases\v%NEW_VER%"

if not "%NEW_VER%"=="%CUR_VER%" (
    powershell -NoProfile -Command "$p = '%CSPROJ%'; $c = [System.IO.File]::ReadAllText($p); $c = [regex]::Replace($c, '<Version>[^<]+</Version>', '<Version>%NEW_VER%</Version>'); $c = [regex]::Replace($c, '<InformationalVersion>[^<]+</InformationalVersion>', '<InformationalVersion>%NEW_VER%</InformationalVersion>'); [System.IO.File]::WriteAllText($p, $c)"
    if errorlevel 1 (
        echo ERROR: Failed to update version in %CSPROJ%.
        pause
        exit /b 1
    )
    echo Updated version: %CUR_VER% -^> %NEW_VER%
) else (
    echo Keeping version: %NEW_VER%
)

echo.
echo Cleaning old Release obj folder...
if exist "src\AionDps.Gui\obj\Release\net9.0-windows7.0" rd /s /q "src\AionDps.Gui\obj\Release\net9.0-windows7.0"
if exist "src\AionDps.Core\obj\Release\net9.0-windows7.0" rd /s /q "src\AionDps.Core\obj\Release\net9.0-windows7.0"

echo Publishing single-file self-contained Vala DPS.exe...
dotnet publish "%CSPROJ%" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o "%OUT_DIR%"
if errorlevel 1 (
    echo.
    echo ERROR: Publish failed!
    pause
    exit /b 1
)

echo.
echo ==============================================
echo   Release ready: v%NEW_VER%
echo ==============================================
powershell -NoProfile -Command "$f = Get-Item '%OUT_DIR%\Vala DPS.exe'; $mb = [math]::Round($f.Length / 1MB, 2); $h = (Get-FileHash $f.FullName -Algorithm SHA256).Hash; Write-Host ('File   : ' + $f.FullName); Write-Host ('Size   : ' + $mb + ' MB (' + $f.Length + ' bytes)'); Write-Host ('SHA256 : ' + $h)"
echo.
echo Opening %OUT_DIR%\ folder and GitHub New Release page...
echo Drag 'Vala DPS.exe' into the release assets, write optional notes, and click Publish release!
echo.

explorer "%~dp0%OUT_DIR%"
start "" "%REPO%/releases/new?tag=v%NEW_VER%&title=Vala+DPS+v%NEW_VER%"
pause
