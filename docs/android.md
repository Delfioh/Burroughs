# Burroughs su Android

L'apk è il motore e basta: **nessun file del gioco**. I dati si preparano sul PC dalla propria copia, si copiano sul telefono in un solo zip, e l'app li importa. Primo apk: 31/12/2026, versione 0.1.0; la 0.1.1 lo stesso giorno. **Mai provato su un telefono vero.**
La versione che conta resta quella per PC (scelta del creatore, 29/12).

Serve: Android 11 o successivo, telefono a 64 bit (`arm64`), circa 3 GB liberi durante l'importazione, la metà dopo aver cancellato lo zip.

## Installare e importare i dati

**1. I dati, sul PC.** Se sul PC si gioca già (`gioca.bat` parte), ci sono: la cartella è `csharp\uscita`. Se no, dalla propria copia `.3ds` (USA), con gli strumenti di [README.md](../README.md):

```
cd tools\extract
cargo run --release -- "C:\percorso\Shin Megami Tensei IV (USA).3ds" C:\smt4-assets --only raw,code
cd ..\..\csharp
dotnet run --project Burroughs.Probe -c Release -- C:\smt4-assets --ffmpeg C:\percorso\ffmpeg.exe
```

**2. Lo zip.** Doppio clic su `csharp\prepara_telefono.bat`: scrive `burroughs-dati.zip` lì accanto. Dentro ci sono file del gioco: va sul proprio telefono e da nessun'altra parte.

**3. Sul telefono.** Copiare `Burroughs.apk` e `burroughs-dati.zip` nella cartella **Download** (cavo USB, "Trasferimento file").

**4. Installare.** Aprire `Burroughs.apk` dal gestore file. Android chiede di permettere le app da quella fonte, e Play Protect può avvisare che non conosce chi l'ha fatta: è firmata da noi, non dal negozio.

**5. Importare.** Aprire Burroughs: "Dai il permesso" porta alla pagina di Android "Accesso a tutti i file", si accende l'interruttore e si torna indietro. Trovato lo zip, "Importa". Alla fine parte il titolo.
Da lì in poi lo zip si può cancellare, e volendo si può togliere anche il permesso.

**Dati nuovi** (dopo aver rilanciato la sonda sul PC): si copia lo zip nuovo in Download, e al prossimo avvio l'app lo propone. I salvataggi del telefono restano.

**Attenzione**: i salvataggi stanno nell'app. Disinstallarla, o "Cancella dati", li porta via. Un apk nuovo installato sopra li tiene, ma solo se firmato con la stessa chiave.

## Che cosa guardare la prima volta

1. Si installa e si apre? L'importazione arriva in fondo?
2. Titolo, New Game, primo evento, prima battaglia vinta: con audio e voci?
3. Al primo tocco compare il controller. Sta fuori da tacca e angoli? È comodo? Grandezza e trasparenza: vedi [visore](visore.md).
4. Quanto è fluido? Start e Select insieme accendono il contatore: fotogrammi, e il peggiore dell'ultimo secondo.
5. Se si chiude da solo: `adb logcat -s godot` da un PC dice perché. Un guasto che non lo chiude si legge a schermo.

## Come è fatto

- `viewer/Importer.cs`: cerca in Download e Documenti (e in `smt4` lì dentro) uno `.zip` con una cartella `uscita`, lo apre in una cartella provvisoria e solo alla fine la mette al posto di quella vecchia. Il nome e la misura dell'ultimo preso stanno in `importato.txt`.
  Provarlo su PC: `Title.tscn -- --importa=cartella`.
- `Where.cs` cerca i dati anche in `Documenti/smt4/uscita`, per chi preferisce scompattare a mano: più lento, e il permesso serve sempre.
- **Rifare l'apk** (`viewer/export_presets.cfg`, `viewer/esporta/`): modelli di esportazione di Godot 4.7.2 .NET, JDK 21, `apksigner`, una chiave di firma **fuori dal repo**. Fatto su Linux con i pacchetti liberi `apksigner` e `adb` di Ubuntu
  messi in una cartella con la forma dell'Android SDK (`build-tools/36.0.0/apksigner`, `platform-tools/adb`): niente SDK di Google. Poi, con percorso, nome e parola della chiave in `GODOT_ANDROID_KEYSTORE_RELEASE_PATH`, `_USER` e `_PASSWORD`:
  `godot --headless --path viewer --import`, poi `godot --headless --path viewer --export-release Android Burroughs.apk`.
- Per Android il visore si compila in .NET 9 (Godot lo vuole), per il resto in .NET 8.

**Provato senza telefono** (31/12): firma valida; nell'apk nessun file del gioco; la stessa esportazione fatta per Linux ha importato 10.596 file da uno zip e giocato da New Game a Naraku, battaglie comprese, senza guasti; importare di nuovo tiene i salvataggi.
**Provato su un telefono** (31/12, 13:47, Realme P3 5G, versione 0.1.0): si installa, importa, e si gioca dal titolo a Naraku. Difetti trovati dal creatore, corretti nella 0.1.1:

- **"Could not save"** nella sessione in cui si importano i dati, e anche il salvataggio automatico zitto zitto non si faceva: la cartella dei salvataggi si decideva all'avvio, quando i dati non c'erano ancora
  (`Story.Shelf`). Rifatto con l'esportazione Linux: importazione, gioco e salvataggio di fila, e riapertura.
- **Caricamenti a scatti**, entrando in battaglia e quando spunta un nemico: il telefono leggeva tutto in quel momento. Adesso la battaglia si crea a schermo nero (`Battle.Idle`, `Foresee`), le sagome dei nemici si leggono una
  volta per zona e poi si copiano (`Herd.Warm`), disegni e brani si svolgono in sottofondo (`EnemySprite.Begin`, `Sounds.Begin`), e le immagini dei menu si tengono fra un menu e l'altro. Su PC la prima battaglia: da 385 a 110 ms,
  da 70 a 6 MB creati in quel fotogramma.
- **Lati delle illustrazioni** oltre 16:9: [visore](visore.md), `Wings`. **60 fotogrammi** come scelta nel titolo: `Pace`.

**Due apk.** Su Android il codice C# si compila mentre si gioca (Mono), e la prima volta che qualcosa succede si sente. `telefono/apk_veloce.sh` ne fa uno col codice già compilato per arm64, 160 MB invece di 103: Mono cerca
`X.dll.so` accanto a `X.dll` (`load_aot_module` in `aot-runtime.c`), e se non gli va bene torna a compilare al volo. Il primo si chiudeva all'avvio: il linker accorciava due istruzioni che Mono riscrive (serve `--no-relax`).
Ora regge in `telefono/androide.sh`, che esegue il codice dell'apk senza telefono (qemu, bionic, il Mono dell'apk): avvio, prove automatiche e ogni metodo del visore, uguale con e senza. **Sul Realme P3 5G parte e va** (il creatore, 31/12, 14:38). Se funziona lo dice il contatore (Start e Select
insieme): "metodi compilati al volo" pochi, invece di migliaia. Stessa chiave: i due si installano uno sull'altro.

### NativeAOT e console

L'apk veloce è **Mono precompilato**: il codice è già in arm64, ma Mono è ancora lì e compila al volo ciò che manca (soprattutto generici sui tipi valore). **NativeAOT** è un'altra cosa: tutto precompilato, niente Mono, niente compilazione al volo.
Interessa per le prestazioni e perché è la strada dei giochi C# su console, dove di norma non si può generare codice mentre si gioca.

- **Il nostro codice è pronto**: `dotnet build -p:IsAotCompatible=true` nel visore dava sei avvisi in due punti (`SavedGame`, `GlbAhead`), tolti il 31/12. I salvataggi usano un lettore scritto alla compilazione (`SavedJson`), e il file resta identico. **Regola**: niente riflessione, niente `JsonSerializer` senza contesto, niente `Reflection.Emit`; quel comando deve restare a zero avvisi.
- **Linux, col gioco vero** (31/12, 17:20): il Godot di serie carica la libreria nativa al posto di Mono, importa 10.595 file, gioca dal prologo a Naraku (bandiera 9), salva e chiude senza errori. Poi il secondo giro di storia: 93 battaglie, taverne, mercanti e fusioni in sette minuti, nessuna eccezione. **Stessi conti della versione normale**: stesso sorgente, stesso salvataggio, stesso seme, i due registri del pilota coincidono riga per riga (705 su 705, 37 battaglie; 31/12, 18:20), e nello stesso tempo la nativa va avanti più del doppio (81 battaglie contro 37, senza disegnare). Serve `telefono/nativo.xml`: Godot chiede per nome a ogni sua classe il campo `NativeName`, il compilatore lo toglieva e nessuno script si agganciava.
- **Android**: `telefono/apk_nativo.sh`. Tutto Burroughs compila in una libreria sola, che nell'Android finto si carica, parte e consegna a un Godot finto le sue funzioni. L'apk 0.1.4 è di 63 MB, contro i 163 del veloce; stessa firma, si installa sopra. Consegnato il 31/12: **su un telefono è ancora da provare**. **Il veloce resta la build primaria (il creatore, 31/12, 20:02).** Il 0.1.4 è provato sul Realme P3 5G (il creatore, 31/12, 19:17): dal titolo a Naraku con svariate battaglie, fluido; resta qualche scatto piccolo, forse nei caricamenti.
- **Console**: FNA pubblica su Xbox e Switch con NativeAOT, quindi il C# non è l'ostacolo. Restano il motore Godot per quella console e il kit del produttore, che è sotto accordo di riservatezza: da qui non si prova.

**Non provato**: suono e memoria in una partita lunga.

## L'altra strada: un editor sul telefono

Aprire il progetto con un editor Godot .NET su Android: `sh attrezzi/per_android.sh` (o `ridotto`, o `librerie ridotto`) prepara `banchi/android/SMT4` e il suo zip, con sorgenti e dati. Serviva prima dell'apk; mai provata. Quello zip va bene anche per l'importatore.
