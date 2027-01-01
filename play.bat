@echo off
rem Compila il visore e lo apre dal titolo. Gli argomenti passano al gioco: gioca.bat --fps=1
rem Godot si cerca in GODOT, poi nella cartella del laboratorio. Se mancano dati nuovi li prende dal gioco estratto, in GIOCO o nel laboratorio.
setlocal
cd /d "%~dp0"
if not defined GODOT set "GODOT=C:\Laboratorio\strumenti\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
if not exist "%GODOT%" (
  echo Non trovo Godot. Scrivi il percorso dell'eseguibile nella variabile GODOT.
  pause
  exit /b 1
)
if not exist "uscita\" (
  echo Mancano i dati: prima va lanciata la sonda sul proprio dump, vedi README.md
  pause
  exit /b 1
)
if not defined GIOCO set "GIOCO=C:\Laboratorio\gioco"
set "MANCA="
if not exist "uscita\battaglia\tabelle\BibleCalcTable.tbb" set "MANCA=1"
if not exist "uscita\interfaccia\GauntletAppTable.tbb" set "MANCA=1"
if not exist "uscita\interfaccia\blackboard\" set "MANCA=1"
if not exist "uscita\interfaccia\SortMenuTable.tbb" set "MANCA=1"
if not exist "uscita\interfaccia\SearchTable.tbb" set "MANCA=1"
if not exist "uscita\interfaccia\SkillInfoMess.mbm" set "MANCA=1"
if not exist "uscita\terminali\terminali.txt" set "MANCA=1"
if not exist "uscita\luoghi\m101_01.glb" set "MANCA=1"
if not exist "uscita\interfaccia\status\luci.json" set "MANCA=1"
if not exist "uscita\interfaccia\automap\am010.png" set "MANCA=1"
if not exist "uscita\luoghi\MapNaviTable.tbb" set "MANCA=1"
if not exist "uscita\luoghi\MapYukaTable.tbb" set "MANCA=1"
if not exist "uscita\luoghi\oggetti\obj_09.glb" set "MANCA=1"
if not exist "uscita\battaglia\risultati\DevilLvUp.bf" set "MANCA=1"
if defined MANCA if exist "%GIOCO%\romfs\" (
  echo Preparo i dati che mancano: Cattedrale, compendio, App, taverna, ordine degli elenchi, crescita dei demoni, terminali, Tokyo e la mappa del mondo. Qualche minuto e circa un giga, una volta sola.
  dotnet run --project Burroughs.Probe -c Release -- "%GIOCO%" --solo battaglia
  dotnet run --project Burroughs.Probe -c Release -- "%GIOCO%" --solo interfaccia
  dotnet run --project Burroughs.Probe -c Release -- "%GIOCO%" --solo terminali
  dotnet run --project Burroughs.Probe -c Release -- "%GIOCO%" --solo luoghi
  dotnet run --project Burroughs.Probe -c Release -- "%GIOCO%" --solo mondo
)
set "CADUTE="
if not exist "uscita\battaglia\morti\boss.tbb" set "CADUTE=1"
findstr /b "caduta" "uscita\battaglia\tabelle\regia.txt" >nul 2>nul || set "CADUTE=1"
findstr /c:"*Dead_12" "uscita\battaglia\tabelle\regia.txt" >nul 2>nul || set "CADUTE=1"
findstr /l /c:" ^20 " "uscita\battaglia\tabelle\regia.txt" >nul 2>nul || set "CADUTE=1"
findstr /l /c:" ?24" "uscita\battaglia\tabelle\regia.txt" >nul 2>nul || set "CADUTE=1"
findstr /l /c:" $44" "uscita\battaglia\tabelle\regia.txt" >nul 2>nul || set "CADUTE=1"
if defined CADUTE if exist "%GIOCO%\romfs\" (
  echo Preparo le morti in battaglia: meno di un minuto, una volta sola.
  if not defined MANCA dotnet run --project Burroughs.Probe -c Release -- "%GIOCO%" --solo battaglia
  dotnet run --project Burroughs.Probe -c Release -- "%GIOCO%" --solo tabelle
)
if not exist "uscita\rito\jakyou_union2.glb" if exist "%GIOCO%\romfs\" dotnet run --project Burroughs.Probe -c Release -- "%GIOCO%" --solo rito
if not exist "uscita\suoni\voci\800101.bcwav" if exist "%GIOCO%\romfs\" (
  echo Preparo i versi dei demoni e le voci degli ospiti: meno di un minuto, una volta sola.
  dotnet run --project Burroughs.Probe -c Release -- "%GIOCO%" --solo suoni
  if not defined MANCA dotnet run --project Burroughs.Probe -c Release -- "%GIOCO%" --solo battaglia
)
if not exist "uscita\interfaccia\clearSave.bf" if exist "%GIOCO%\romfs\" if not defined MANCA dotnet run --project Burroughs.Probe -c Release -- "%GIOCO%" --solo interfaccia
if not exist "uscita\luoghi\SearchPointTable.tbb" if exist "%GIOCO%\romfs\" (
  echo Preparo la polvere e i segni della mappa: meno di un minuto, una volta sola.
  if not defined MANCA dotnet run --project Burroughs.Probe -c Release -- "%GIOCO%" --solo luoghi
)
set "PAROLE="
if not exist "uscita\battaglia\schiere\LegionScr.bf" set "PAROLE=1"
if not exist "uscita\luoghi\ibutu_scr.bf" set "PAROLE=1"
if not exist "uscita\eventi\SubQuestGuest.mbm" set "PAROLE=1"
if not exist "uscita\luoghi\dominii.txt" set "PAROLE=1"
if defined PAROLE if exist "%GIOCO%\romfs\" (
  echo Preparo le voci delle Orde, di chi si accompagna e di Burroughs che cerca: qualche minuto, una volta sola.
  if not defined MANCA if not defined CADUTE dotnet run --project Burroughs.Probe -c Release -- "%GIOCO%" --solo battaglia
  if not defined MANCA dotnet run --project Burroughs.Probe -c Release -- "%GIOCO%" --solo luoghi
  dotnet run --project Burroughs.Probe -c Release -- "%GIOCO%" --solo eventi
)
dotnet build viewer --nologo -v q
if errorlevel 1 (
  echo La compilazione non e' riuscita: gli errori sono qui sopra.
  pause
  exit /b 1
)
"%GODOT%" --path viewer Title.tscn -- %*
