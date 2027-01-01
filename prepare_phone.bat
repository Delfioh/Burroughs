@echo off
rem Prepara i dati per il telefono: burroughs-dati.zip, da copiare nella cartella Download. Dentro ci sono file del gioco: resta tuo.
cd /d "%~dp0"
if not exist uscita\titolo (echo Mancano i dati: prima gioca.bat, o la sonda come dice README.md & pause & exit /b 1)
if exist burroughs-dati.zip del burroughs-dati.zip
echo Preparo lo zip, ci vuole qualche minuto...
"%SystemRoot%\System32\tar.exe" -a -c -f burroughs-dati.zip --exclude=uscita/modelli --exclude=uscita/salvataggi uscita -C ..\config hud_layouts.txt
if errorlevel 1 (echo Non e' riuscito & pause & exit /b 1)
echo Fatto: %cd%\burroughs-dati.zip
echo Copialo nella cartella Download del telefono e apri Burroughs.
pause
