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
- ModPlayer (Petrův): MOD se přehrávači nepřizpůsobuje, ověření porovnává po jednotlivých krocích, takže odchylku tempa
  i rychlosti vzorků jen změří. Před opravou (commit `d7e3586`) hrál o 1,27 % pomaleji a vzorky o 1,01 % pomaleji;
  s opravou z PR 1 (commit `3024dec`) tempo +0,023 % a vzorky +0,06 % (podrobně sekce Nálezy v ModPlayeru).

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
ModPlayer: ověření hraje režim Stereo (plné stereo Amigy). StereoPan před opravou při hodnotě < 100 smíchal kanály
do mona (nález M3); od PR 1 je hodnota oddělení kanálů 0–100 a 100 je totéž co režim Stereo.

Petrovo zadání: groove z obou reproduktorů stejně; v bubenických přechodech údery střídavě doleva a doprava;
při salvách přechodů postupný přejezd zprava doleva, příště zleva doprava.

Technika: 8xx (panorama) ProTracker na Amize ani ModPlayer neumí (ModPlay.cs, efekt 0x08 „not supported in the mixing“);
kanály 1+4 vlevo, 2+3 vpravo. Poloha = úder současně v kanálu 1 (L) a 2 (R) s hlasitostí Cxx; rychlost a BPM se
přesunou do kanálů 3 a 4.

Navržený algoritmus: přechod = ≥ 3 kroky za sebou jen ze SN, T1–T3, CL bez pauzy; salva = v přechodu ≥ 4× stejný
úder → přejezd přes celou šířku, směr se střídá od salvy k salvě; přechod bez salvy → střídavě L/P; ostatní střed.

Schváleno (Petr, R1–R3): R1 mono zůstane, stereo jako druhý soubor `rythmizer-demo-stereo.mod`; R2 střed 45 + 45
= stejný výkon jako 64 z jedné strany; R3 osamocené tomy na pevné místo jako na soupravě: T1 vlevo, T2 střed,
T3 vpravo.

Změna (Petr, 6. 12. 2026 po poslechu: „to plynulé přecházení zleva doprava a vice versa není vůbec pěkné“,
„vše jde na střed, jen bubny kromě BassDrumu jsou cik cak, když jsou v kadenční salvě“): přejezd, střídání ostatních
úderů přechodu a tomy na místě soupravy (R3) zrušeny. Salva = aspoň 3 kroky za sebou jen ze SNARE a TOM 1–3, bubny
se v ní smějí měnit; liché údery zcela vlevo, sudé zcela vpravo, další salva naopak. Vše ostatní včetně BASS DRUM
a CLAPS uprostřed. Hranice 3 kroky je převzatá z dřívějšího pravidla přechodu: v demu je 157× samotný buben
a 28× dvojice, ty zůstanou uprostřed (Petr R16: ponechat). Pravidla jsou definice `Program.Stereo` v `Program.cs`
(typ `StereoRules`), kterou jde změnit a přeložit bez zásahu do plánovače (Petr R17).

## Nálezy v ModPlayeru: ověřeno proti opravě z PR 1

Nálezy pocházejí z commitu `d7e3586` (main). Petr 6. 12. 2026 po opravě: ověřit proti nové verzi. Měřeno proti
větvi `fix/crashes-and-playback-accuracy`, commit `3024dec` (PR https://github.com/ByPS128/ModPlayer/pull/1, v době
měření otevřený draft), worktree `C:\repo\github\ByPS\ModPlayer-worktrees\crashes-and-playback-accuracy`; ověřovák
renderoval ModPlayer v režimu Stereo. PR je mergnutý (`ed0d5ad`); ověřovák zase odkazuje na hlavní checkout
`C:\repo\github\ByPS\ModPlayer` (main `2f992d0`, proti `3024dec` změněný jen `Program.cs`, který ověřovák nepoužívá),
výsledky se nezměnily. Podrobnosti oprav: ModPlayer `docs/ADR/adr_2026_12_06_PR1_opravy-padu-a-presnosti.md`,
zbylé odchylky: ModPlayer `docs/plans/odlozene-nalezy-prehravace.md` (body 12 a 13).

| # | Původní nález (`d7e3586`) | Stav na `3024dec` | Naměřeno / doloženo |
|---|---|---|---|
| M1 | `ModPlay.Read`: tick `SampleRate / (BPM * 2 / 5)` celočíselně, řádek 112,857 ms (+1,27 %) | **opraveno** (`NextTickSamples`: 2,5 / BPM s, zlomek do dalšího ticku) | Verify: řádek 111,465 ms, tempo +0,023 % proti kroku originálu, za píseň +27 ms; zbývá jen nemodelované kvantování časovače CIA (+0,0075 % proti ProTrackeru, jejich bod 13) |
| M2 | `Period2Frequency` s 7 027 730,74 a ořez `deltapos`: vzorky o 1,01 % pomalejší | **opraveno** (hodiny PAL 7 093 789,2 Hz); ořez `deltapos` trvá (jejich bod 12) | Verify: vzorky o +0,06 % déle; výpočet +0,076 % (27 907,0 Hz místo 27 928,3 Hz); libopenmpt ve stejném měření −0,06 %, rozdíl je v šumu měření |
| M3 | StereoPan: `/ (_stereoPanValue / 100 + 1)` celočíselně, pod 100 mono | **opraveno** | kód: oddělení 0–100, přimíchá (100 − hodnota) / 200 protějšího, hodnota omezená na 0–100; Verify StereoPan nerenderuje (režim Stereo beze změny: poloha 174 úderů přesně, šířka 100 %) |
| M4 | `WriteWaveData` přeteče int pro 2 min | **opraveno** | kód: výpočet v `long`, frekvence · ms / 1000 · bajty na snímek; test ModPlayeru `WriteWaveDataTests` (nespouštěl jsem) |
| M5 | `SetMasterVolume`: `vol -= 255 - 1` | **opraveno** | kód: `vol -= 256`; test ModPlayeru `VolumeTableTests` (nespouštěl jsem) |

Navíc v opravě: `Read()` nepíše tečky do konzole; ověřovák proto už konzoli při renderu neodpojuje. Nový nález
z měření není (všechny hodnoty v šumu kolem předpovědi).

R8 (hlídat u ModPlayeru tempo a rychlost vzorků mezemi jako u libopenmpt) a R9 (renderovat i StereoPan) Petr
zamítl: měřítkem je standard ProTracker M.K. se 4 kanály (v ověření ho zastupuje libopenmpt); ModPlayer je zdroj
know-how a odkazů na zdroje, ne cílový přehrávač. V ověřováku zůstává jen jako druhý přehrávač bez vlastních mezí
tempa a výšky.

## Co se nedělá

- `Program2.cs` zůstává beze změny (mrtvý kód, Petr si nepamatuje proč tam je).
- ModPlayer se z tohoto projektu nemění; opravy jdou v jeho repu (PR 1), zbylé odchylky jsou tam v odložených
  nálezech 12 a 13.
