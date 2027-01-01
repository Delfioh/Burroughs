@echo off
rem Prepares the data for a phone: burroughs-dati.zip, to be copied to its Download folder. It contains files of the game: it is for your own phone only.
cd /d "%~dp0"
if not exist uscita\titolo (echo The data is missing: convert your dump first, as explained in README.md & pause & exit /b 1)
if exist burroughs-dati.zip del burroughs-dati.zip
echo Writing the zip. This takes a few minutes...
"%SystemRoot%\System32\tar.exe" -a -c -f burroughs-dati.zip --exclude=uscita/modelli --exclude=uscita/salvataggi uscita -C config hud_layouts.txt
if errorlevel 1 (echo It failed & pause & exit /b 1)
echo Done: %cd%\burroughs-dati.zip
echo Copy it to the phone's Download folder and open Burroughs.
pause
