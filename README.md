# Display Tuner

App per Windows che regola gamma, luminosità e colori dello schermo, con preset e profili automatici per i giochi. Agisce sulle impostazioni di Windows, del driver e del monitor: nessun overlay e nessuna modifica ai giochi.

![Finestra di Display Tuner](screenshot.png)

## Funzioni

- **Luce:** gamma, esposizione, luminosità, contrasto, punto di nero, ombre, alte luci e curva dei toni disegnabile.
- **Colore:** temperatura (1000–10000K), tinta e canali rosso, verde e blu.
- **Solo NVIDIA:** vividezza, bianco e nero, filtri per protanopia, deuteranopia e tritanopia.
- **Nitidezza:** usa il controllo interno del monitor, se accessibile tramite DDC/CI.
- **Preset:** applicabili con scorciatoie da tastiera o con i pulsanti centrale e laterali del mouse, anche durante il gioco. Si esportano e importano come file JSON.
- **Profili per gioco:** il preset si attiva all'apertura del programma. Alla chiusura tornano le regolazioni di prima.
- **Riposo occhi:** bianco caldo, modalità notte e attenuazione, sopra qualsiasi preset.
- **Più schermi:** regolabili insieme o uno alla volta.

## Requisiti

- Windows 10 o 11 a 64 bit
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) per compilare; per la sola esecuzione basta il .NET 10 Desktop Runtime

## Compilare e avviare

```powershell
git clone https://github.com/andreakarasho/DisplayTuner.git
cd DisplayTuner
dotnet publish DisplayTuner -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o app
.\app\DisplayTuner.exe
```

Con `--tray` l'app parte ridotta a icona.

## Uso

- Doppio clic su un cursore per riportarlo al valore neutro.
- La X nasconde la finestra e lascia attive le regolazioni. Per uscire e ripristinare i colori originali: clic destro sull'icona vicino all'orologio, poi **Esci**.
- La vividezza a 0 corrisponde al valore già impostato nel pannello NVIDIA.
- Windows può rifiutare le regolazioni estreme: l'app applica la più vicina accettata e lo segnala. **Opzioni → Gamma esteso** rimuove il limite scrivendo `GdiIcmGammaRange` nel registro. Servono i permessi di amministratore e un riavvio.

Le impostazioni sono in `%APPDATA%\DisplayTuner`. Finché lo schermo è modificato, la cartella contiene anche `recovery.json` con i valori originali: se l'app si chiude in modo anomalo, li recupera all'avvio successivo.

## Limiti

- **HDR non supportato:** con HDR attivo i risultati non sono affidabili.
- Vividezza e filtri usano funzioni NVIDIA non documentate: un aggiornamento del driver potrebbe disattivarli.
- La saturazione AMD non è supportata. Le regolazioni di luce e colore basate sulla gamma non dipendono dalla marca della scheda.
- Altri programmi che cambiano la gamma, come f.lux, possono entrare in conflitto.
- Provata finora con un solo monitor e una scheda NVIDIA RTX 4080.

## Test

```powershell
dotnet run --project DisplayTuner.Tests
```

`dotnet run --project DisplayTuner.Tests -- hw` prova lo schermo vero: i colori cambiano per circa due secondi e poi tornano com'erano. Chiudi prima l'app.

## Riferimenti

I dati sulle funzioni NVIDIA non documentate vengono da [novideo_srgb](https://github.com/ledoge/novideo_srgb) e [NvAPIWrapper](https://github.com/falahati/NvAPIWrapper). Le simulazioni del daltonismo usano le matrici di Machado et al. (2009).
