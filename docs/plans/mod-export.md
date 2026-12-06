# Plán: převod Atari dema Rythmizer na Amiga MOD

Zadání (Petr, 6. 12. 2026): projekt má sledovat, kdy se jaký zvuk přehrává, a sestavit Amiga MOD
s vyextrahovanými vzorky, který zní stejně jako Atari demo. Ověřit přehráním (Petrův `C:\repo\github\ByPS\ModPlayer`).

## Výchozí stav (před úpravou)

- `Program.cs` sledoval jas 10 buněk 8×8 px (značka `●` vlevo od řádku nástroje), úder hlásil do konzole
  a ffmpegem vyřízl jeden WAV na nástroj. MOD nevznikal. `Program2.cs` je starší varianta, nikde se nevolá.
- Originály zálohované mimo projekt (složka není v gitu): scratchpad session `backup-original`.

## Zjištění z videa a zvuku (ověřeno měřením, skripty v scratchpadu session `a01`–`a22`)

| Co | Hodnota | Jak zjištěno |
|---|---|---|
| Video | 336×240, 24,9304 fps = PAL 49,8607 Hz / 2, záznam z YouTube | ffprobe |
| Zvuk | AAC 128 kbit/s, L = R (mono), pásmo do 16 kHz | ffprobe, spektrum |
| `demo-song.mp3` | převod z MP4 (tag `isomiso2mp41`), začíná v 9,6226 s MP4, korelace 0,9975 | nepoužívat |
| Části videa | 0–5,5 s titulek DRUM SYNTH (se zvukem), 5,5–9,87 s RECORD, od 9,87 s PLAY, konec 126,6 s na kroku 1047 | snímky |
| Mřížka obrazovky | značka nástroje k: buňka x=32, y=32+8k (k=0..9); počítadlo STEP NUMBER: 5 buněk x=136+8d, y=168, inverzní ROM font | pixelová mapa |
| Jas značky | jen 0 nebo 65,5–71,5 (práh 68 starého kódu leží uprostřed svítících hodnot) → práh 50 | histogram |
| Počítadlo | čte se bez chyb (shoda s ROM fontem Atari, max 1 bit), roste vždy o 1, 1048 kroků (0–1047) | OCR |
| Krok | 0,1114391 s (zvuk) = 0,1114383 s (video), konstantní celou píseň, odchylky ±4 ms bez vzoru → tempo NENÍ vázané na VBLANK | lineární fit |
| Zvuk vs. obraz | zvuk začíná na kroku do ±1,3 ms (všechny nástroje), obraz je o ~40 ms napřed | onsety |
| Polyfonie | žádná: každý zvuk je kratší než krok, další krok začíná v tichu | délky zvuků |
| Délky zvuků | BD 26 ms, WB 37, HHc 38, T1 63, T2 75, T3 88, SN/CL/HHa ~100 ms (stejné bez ohledu na další krok) | ticho po zvuku |
| Horní propust záznamu | 1. řád, τ = 157,9 ms (5 úseků ticha, p10–p90 157,7–158,0) | fit exponenciály |
| Výstup POKEY | unipolární pulsy od nuly, v tichu nula (86–100 % úderů) | inverze horní propusti |
| Značky ve videu | krátké zvuky (BD, HHc, WB) svítí < 2 atari snímky → video (každý 2. snímek) je mine; v 1. snímku kroku občas dosvítí značka předchozího kroku | porovnání se zvukem |
| Výsledná osa | 1048 kroků: HHc 298, HHa 32, SN 148, BD 268, T1 55, T2 46, T3 50, WB 98, CL 29, ticho 24 | značka + zvuk |

## Rozhodnutí (settled)

1. **Nástroj v kroku:** spolehlivá značka (svítí i mimo 1. snímek kroku, nebo se v kroku nově rozsvítí) → značka;
   jinak klasifikace podle zvuku (nejbližší medián tříd natrénovaných na krocích se spolehlivou značkou); jinak ticho.
   Ze 14 neshod značka × zvuk měl zvuk vždy nízkou jistotu (poměr vzdáleností 0,81–0,99), rozhoduje značka.
2. **Vzorky:** jeden typický úder na nástroj (medoid podle metriky ověření), převedený na výstup POKEY
   inverzí horní propusti (unipolární, se stejnosměrnou složkou), nula = úroveň před úderem, 2 ms dojezd.
   Průměrovat nelze (šumové zvuky se úder od úderu liší).
3. **Nota A-3, perioda 127** (27 928 Hz na PAL): perioda ≥ 124 přehraje i skutečná Paula; B-3 by spektrum zlepšila
   jen o 0,1 dB.
4. **Tempo:** rychlost 7, BPM 157 (řádek 111,457 ms, +0,016 %, za píseň +18 ms), volí se výpočtem z naměřeného kroku.
5. **Jeden kanál**, hlasitost 64, společné měřítko všech vzorků (zachová poměr hlasitostí). První slovo vzorku = 0
   (konvence ProTrackeru pro vzorek bez smyčky).
6. **Zdroj zvuku:** stopa v MP4.

## Ověření

- Prototyp (Python, libopenmpt přes ffmpeg): obálky úderů korelují s originálem stejně jako údery originálu mezi
  sebou; spektrum se liší o 2,2–4,4 dB (údery originálu mezi sebou 1,7–4,1 dB); časování ±3 ms.
- ModPlayer (Petrův): tick = `SampleRate / (BPM * 2 / 5)` celočíselně → při BPM 157 hraje o 1,27 % pomaleji;
  `Period2Frequency` používá 7 027 730,74 místo PAL 7 093 789,2 → výška o 0,93 % nižší. MOD se tomu nepřizpůsobuje,
  ověření to zohlední (porovnání po jednotlivých krocích).

## Struktura řešení (dodáno 6. 12. 2026)

- `AtariDrumSynthDemo2AmigaMod` (exe): video → osa kroků → zvuk → vzorky → MOD; výstup `output/`
  (`rythmizer-demo.mod`, `rythmizer-demo-stereo.mod`, `samples/*.wav`, `timeline.csv`). Použití: README.md.
- `AtariDrumSynthDemo2AmigaMod.Verify` (exe): přehraje oba MODy přes libopenmpt i ModPlayer (ProjectReference
  `..\..\ModPlayer\src\ModPlayer\ModPlayer.csproj`), porovná každý úder s originálem (spektrum, obálka, časování,
  rychlost přehrávání vzorků, poloha ve stereu), zapíše WAV k poslechu do `output/verify/`; návratový kód 0 = prošlo.
- `AtariDrumSynthDemo2AmigaMod.Tests` (xUnit, 82 testů); čtyři cílené mutace (dosvit značky, směr střídání, délka
  smyčky v hlavičce, tiché první slovo vzorku) testy zachytí.
- Pasti z vývoje: v Pythonu `np.concatenate` se seznamem změní int8 na int64 (vzorek zapsaný po 8 B); měření výšky tónu
  z autokorelace na rychlost přehrávání nereaguje, správně je časové měřítko proti vzorku z MODu s posunem hledaným
  u každého měřítka; render začíná notou v čase 0, detektor začátků po tichu potřebuje ticho před ní (ověřovák
  přidává 0,5 s).

## Přání: stereo verze (Petr, 6. 12. 2026), R1–R3 schváleno

Petr 6. 12. 2026: R1 ano, R2 ano, R3 ano. Navíc (oprava mé chyby): mono verze hrála jen v kanálu 1 = jen vlevo;
mono teď hraje každý úder uprostřed (kanál 1 i 2 na 45). Rychlost a BPM jsou v kanálech 3 a 4.
Tomy mimo přechod: poloha ±0,6 (ne krajní), jako na skutečné soupravě; konstanta `StereoPlanner.KitTomPan`.
ModPlayer v režimu StereoPan s hodnotou < 100 míchá kanály celé do sebe (`_stereoPanValue / 100 + 1` celočíselně = 1),
stereo v něm tedy zní mono; ověření hraje ModPlayer v režimu Stereo. Jen nahlásit, ModPlayer neměnit.

Petrovo zadání: groove z obou reproduktorů stejně; v bubenických přechodech údery střídavě doleva a doprava;
při salvách přechodů postupný přejezd zprava doleva, příště zleva doprava.

Technika: 8xx (panorama) ProTracker na Amize ani ModPlayer neumí (ModPlay.cs, efekt 0x08 „not supported in the mixing“);
kanály 1+4 vlevo, 2+3 vpravo. Poloha = úder současně v kanálu 1 (L) a 2 (R) s hlasitostí Cxx; rychlost a BPM se
přesunou do kanálů 3 a 4.

Navržený algoritmus: přechod = ≥ 3 kroky za sebou jen ze SN, T1–T3, CL bez pauzy; salva = v přechodu ≥ 4× stejný
úder → přejezd přes celou šířku, směr se střídá od salvy k salvě; přechod bez salvy → střídavě L/P; ostatní střed.

Otevřené: R1 (mono zůstane, stereo jako druhý soubor `rythmizer-demo-stereo.mod`, doporučeno), R2 (střed 45 + 45
= stejný výkon jako 64 z jedné strany, doporučeno), R3 (osamocené tomy na pevné místo jako na soupravě: T1 vlevo,
T2 střed, T3 vpravo; můj návrh navíc).

## Nálezy v ModPlayeru: držet, konfrontovat s opravenou verzí až na Petrův pokyn

Petr 6. 12. 2026: ModPlayer se opravuje v jiném vlákně; nálezy podržet a po jeho pokynu je ověřit proti nové verzi
(znovu pustit `AtariDrumSynthDemo2AmigaMod.Verify` a přečíst ModPlay.cs / ModPlay.SupportMethods.cs z `origin/main`).
Stav kódu, ze kterého nálezy jsou: commit `d7e3586`.

- M1: `ModPlay.Read`: `samplesPerBeat = SampleRate / (_beatsPerMinute * 2 / 5)` celočíselně → při BPM 157 řádek
  112,857 ms místo 111,457 ms (+1,27 %). Ověřeno renderem.
- M2: `Period2Frequency` = 7027730,742134 / (2·perioda) místo PAL 7093789,2 a `deltapos` oříznutý na int → vzorky
  o 1,01 % pomalejší (perioda 127: 27 648,6 Hz místo 27 928,3 Hz). Ověřeno renderem (měřítko proti vzorku z MODu).
- M3: StereoPan: `rightSample / (_stereoPanValue / 100 + 1)` celočíselně → při hodnotě < 100 dělí 1, kanály se smíchají
  celé, stereo zní mono. Odvozeno z kódu; Program.cs volá `SetStereoPan(50)`.
- M4: `WriteWaveData`: `SampleRate * milliseconds * bufferBytesPerPosition` v int přeteče pro 2 min (44100 · 120000) →
  záporný počet bajtů, smyčka nezapíše nic. Odvozeno z kódu, nespuštěno.
- M5 (drobnost): `SetMasterVolume`: `vol -= 255 - 1` → záporné vzorky posunuté o +2 (−1 → +1). Odvozeno z kódu.

## Co se nedělá

- `Program2.cs` zůstává beze změny (mrtvý kód, Petr si nepamatuje proč tam je).
- ModPlayer se nemění (odchylky jen nahlásit).
