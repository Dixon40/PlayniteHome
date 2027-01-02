@echo off
setlocal
cd /d "%~dp0"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "PN=%LOCALAPPDATA%\Playnite"
if not "%~1"=="" set "PN=%~1"
if not exist "%PN%\Playnite.SDK.dll" (
  set /p "PN=Playnite-Ordner eingeben (dort liegt Playnite.SDK.dll): "
)
if not exist "%PN%\Playnite.SDK.dll" goto nosdk
if not exist out mkdir out
"%FW%\csc.exe" /nologo /target:library /optimize+ /utf8output /codepage:65001 ^
  /out:out\PlayniteHome.dll ^
  /reference:"%PN%\Playnite.SDK.dll" ^
  /reference:"%FW%\WPF\PresentationFramework.dll" ^
  /reference:"%FW%\WPF\PresentationCore.dll" ^
  /reference:"%FW%\WPF\WindowsBase.dll" ^
  /reference:"%FW%\System.Xaml.dll" ^
  /reference:"%FW%\System.Drawing.dll" ^
  /reference:"%FW%\System.Windows.Forms.dll" ^
  /resource:src\HomeView.xaml,HomeView.xaml ^
  /resource:src\Logo.png,Logo.png ^
  /resource:src\HomeLogo.png,HomeLogo.png ^
  /resource:src\Background.xaml,Background.xaml ^
  /resource:src\Backgrounds\wave-a.png,Background.wave-a.png ^
  /resource:src\Backgrounds\wave-b.png,Background.wave-b.png ^
  /resource:src\Backgrounds\sparkle.png,Background.sparkle.png ^
  /resource:src\Backgrounds\silk.png,Background.silk.png ^
  /resource:src\Backgrounds\swell.png,Background.swell.png ^
  /resource:src\Backgrounds\bloom.png,Background.bloom.png ^
  /resource:src\Backgrounds\sheen.png,Background.sheen.png ^
  /resource:src\Backgrounds\contour.png,Background.contour.png ^
  src\*.cs
if errorlevel 1 goto failed
copy /y extension.yaml out\ >nul
copy /y icon.png out\ >nul
if errorlevel 1 goto failed
copy /y THIRD-PARTY.txt out\ >nul
xcopy /y /i src\Localization out\Localization >nul
if errorlevel 1 goto failed
if exist PlayniteHome.pext del PlayniteHome.pext
powershell -NoProfile -Command "Add-Type -A System.IO.Compression.FileSystem; [IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path 'out').Path, (Join-Path (Get-Location).Path 'PlayniteHome.pext'))"
if errorlevel 1 goto failed
echo.
echo Fertig: PlayniteHome.pext - jetzt doppelklicken.
pause
exit /b 0
:nosdk
echo Playnite.SDK.dll wurde nicht gefunden.
pause
exit /b 1
:failed
echo.
echo Fehler beim Bauen. Bitte die Meldungen oben kopieren.
pause
exit /b 1
