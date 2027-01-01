@echo off
rem Builds the viewer and opens it at the title. Arguments are passed to the game: play.bat --fps=1
rem Set GODOT to the Godot 4.7.2 .NET executable, and GAME to the folder written by tools/extract.
setlocal
cd /d "%~dp0"
if not defined GODOT (
  echo Set the GODOT variable to the path of the Godot 4.7.2 .NET executable.
  pause
  exit /b 1
)
if not exist "%GODOT%" (
  echo Godot was not found at "%GODOT%".
  pause
  exit /b 1
)
set "MISSING="
for %%F in (
  "battaglia\tabelle\BibleCalcTable.tbb" "battaglia\risultati\DevilLvUp.bf" "battaglia\morti\boss.tbb" "battaglia\schiere\LegionScr.bf"
  "interfaccia\GauntletAppTable.tbb" "interfaccia\SortMenuTable.tbb" "interfaccia\SearchTable.tbb" "interfaccia\SkillInfoMess.mbm"
  "interfaccia\status\luci.json" "interfaccia\automap\am010.png" "interfaccia\clearSave.bf"
  "terminali\terminali.txt" "rito\jakyou_union2.glb" "suoni\voci\800101.bcwav" "eventi\SubQuestGuest.mbm"
  "luoghi\m101_01.glb" "luoghi\MapNaviTable.tbb" "luoghi\MapYukaTable.tbb" "luoghi\SearchPointTable.tbb" "luoghi\ibutu_scr.bf" "luoghi\dominii.txt" "luoghi\oggetti\obj_09.glb"
) do if not exist "uscita\%%~F" set "MISSING=1"
if not defined MISSING goto build
if not defined GAME goto nodata
if not exist "%GAME%\romfs\" goto nodata
echo Some converted data is missing or older than this version. Converting: several minutes, once.
dotnet run --project Burroughs.Probe -c Release -- "%GAME%"
:build
dotnet build viewer --nologo -v q
if errorlevel 1 (
  echo The build failed: the errors are above.
  pause
  exit /b 1
)
"%GODOT%" --path viewer Title.tscn -- %*
exit /b
:nodata
echo The converted data is missing or older than this version. Convert your own dump as explained in README.md,
echo or set the GAME variable to the folder written by tools/extract and run this file again.
pause
exit /b 1
