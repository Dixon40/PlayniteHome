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
  /resource:HomeView.xaml,HomeView.xaml ^
  /resource:Logo.png,Logo.png ^
  /resource:Background.xaml,Background.xaml ^
  /resource:Backgrounds\wave-a.png,Background.wave-a.png ^
  /resource:Backgrounds\wave-b.png,Background.wave-b.png ^
  /resource:Backgrounds\sparkle.png,Background.sparkle.png ^
  /resource:Backgrounds\silk.png,Background.silk.png ^
  /resource:Backgrounds\swell.png,Background.swell.png ^
  /resource:Backgrounds\bloom.png,Background.bloom.png ^
  /resource:Backgrounds\sheen.png,Background.sheen.png ^
  /resource:Backgrounds\contour.png,Background.contour.png ^
  HomePlugin.cs HomeView.cs HomeEdit.cs Suggest.cs Week.cs Stats.cs InstallDates.cs Achievements.cs Giveaways.cs Settings.cs OverlayWindow.cs Hltb.cs Updates.cs CoverRows.cs HomeBackground.cs ImageBackground.cs WhatsNew.cs Log.cs DescriptionView.cs GifImage.cs HtmlBlocks.cs DetailBanner.cs DetailExtras.cs FogLayer.cs AvifContainer.cs LiveUpdate.cs TextMenu.cs StickyColumn.cs PageWidth.cs Collapse.cs
if errorlevel 1 goto failed
copy /y extension.yaml out\ >nul
copy /y THIRD-PARTY.txt out\ >nul
xcopy /y /i Localization out\Localization >nul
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
