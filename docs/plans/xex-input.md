# Plán: druhý vstup, program Rythmizer AT1 (XEX)

Zadání (Petr, 6. 12. 2026): vzít aplikaci Rythmizer jako druhý vstup, porozumět jejímu kódu, vytáhnout zvuky a demo
song a stávajícím kódem z toho udělat MOD mono i stereo. Aplikace se na začátku zeptá, který vstup zpracovat (video,
nebo Atari program); vstup se promítne do názvu výstupu. K XEX patří MD s mapou programu (co je na které adrese).

## Rozhodnutí (settled)

- Vstup je jen XEX `Resources/rythmizer-at1-v2.xex` (= druhý soubor kazety bajt po bajtu; vytažený z `.cas`, MD5 shodná
  s `D:\Hry\Atari\Dema\Rythmizer AT1 (v2).xex`). Kazetový vstup se nedělá (Petr). v1 smazána (Petr, R11).
- R13 (Petr: „B, bude to pecka“): zvuky a časování z **vlastního emulátoru v C#** (6502 + POKEY + časování DMA ANTICu),
  ne z atari800 přes Node (R12 nahrazeno). atari800 (WASM z `C:\repo\github\ByPS\atari-xl-tetris\web\vendor`) slouží
  jen jako měřítko při vývoji: jeho nahrávka dema je ve scratchpadu session (`emu/audio_s16_44100.raw`, D stisknuto ve
  snímku 300); do repa se nekopíruje.
- Data písně se čtou z XEX staticky v C# (bez emulátoru).

## Návrh emulátoru (B)

- `Cpu6502`: všechny dokumentované opkódy, přesné cykly (přechod stránky, skoky), BCD.
- Časování: PAL 312 řádků × 114 cyklů, 1 773 447 Hz. DMA ANTICu z display listu (`$24F2`): obnova paměti 9 cyklů na
  řádek, mód 2 = 40 (jména) + 40 (data znaků) na prvním řádku a 40 na dalších, instrukce DL 1 + 2 za LMS; obrazovka od
  řádku 8; od řádku 248 VBI: OS obsluhu nespouštím, jen spotřebuje N cyklů CPU (N = 592, kalibrace níže).
- `Pokey`: děliče 64 kHz (28 cyklů) a 15 kHz (114 cyklů) podle AUDCTL, polynomy poly4/5/9/17 běží na 1,79 MHz, distorze
  (bit 7 = bez hradlování poly5, bit 5 = čistý tón, bit 6 = poly4), volume only; výstup = součet kanálů, průměr
  na 4 × 44,1 kHz, pak FIR dolní propust (Kaiser, 257 koeficientů, mez 0,95 × Nyquist jako MZPOKEY v atari800)
  a decimace 4:1.
- Běh: obraz z `RythmizerUnpacker`, start `$2540`, OS stub pro `JSR $E465`, do `CH` ($02FC) se vloží klávesa D;
  začátek kroku = PC na čtení dat v PLAY smyčce (`LDA ($CC),Y`).

## Zjištění (ověřeno: disassembly + běh v atari800 + porovnání s videem)

- XEX: segment `$2A80–$42FF` = bootovací obraz kazety (hlavička `11 31 00 07 80 18`: 17 záznamů, load `$0700`),
  segment `$4300` = kopie 25 stránek `$2A80→$0700`, `JSR $0706`, `JSR $1880`, `JMP (DOSVEC)`; RUNAD `$4300`.
- Zavaděč `$0706`: tabulka 17 záznamů po 6 B na `$079F` (počet, konec cíle, konec zdroje), kopie odzadu se
  zdrojem nulovaným; pak `JSR $B800` (prázdná obrazovka), `JMP $2540`. Statické rozbalení = paměť emulátoru bajt po
  bajtu (`$2540–$35FF`, `$B800–$B8FF`); jinak jen proměnné `$2000–$200A`.
- Program `$200B–$333B` (= někdejší v1). Obrazovka 24 řádků × 40 B od `$200B`, DL `$24F2`, start `$2540`.
- Nástroje = rutiny, 9 iterací × zpoždění `$271E` (délka = proměnná tempa `$2002`; demo 8, po startu 7); zvuk dělá POKEY
  kanál 1 (šum poly17) + kanál 2 (čistý tón); časování smyčkou CPU, proto krok není násobkem snímku.
- Rutina začíná `LDA #$54 / STA <značka>`: adresa značky určuje řádek (nástroj) → mapování klávesa → nástroj jde
  vyčíst z kódu. Kódy: `$1F` HHc, `$1E` HHa, `$1A` SN, `$21` BD, `$18` T1, `$1D` T2, `$1B` T3, `$33` WB, `$35` CL, `$07` SKIP.
- Demo `$2E5D–$333A`: 1246 kroků (bajt = kód klávesy), konec `$64` na `$333B`, pak se hraje znovu od začátku.
  Prvních 1048 kroků se shoduje s osou z videa ve všech krocích. Demo: tempo 8, snare tón `$18`, výška 1.
- atari800: výstup unipolární (ticho = 0), bez horní propusti → vzorky bez inverze (α = 1). Tempo emulátoru je proti
  nahrávce z YouTube o 0,023 % rychlejší (23 ms za 100 s).
- Chyba v originále: CLAPS zapisuje místo AUDC2 na `$D5EB`, kanál 2 u něj zůstává tichý.

## Postup implementace

1. `Atari/XexFile` (segmenty), `Atari/RythmizerImage` (kopie na `$0700` + rozbalení záznamů, kontrola vzorů kódu),
   `Atari/RythmizerProgram` (adresa dema z `$2A06`, tempo z obsluhy klávesy D, mapování z dispečeru a značek).
2. Emulátor (`Cpu6502`, `Pokey`, `AtariMachine`), běh dema s přesnými časy začátků kroků a zvukem 44,1 kHz;
   ověření proti nahrávce atari800 (časování kroku, zvuk nástrojů metrikou `HitSimilarity`).
3. Pipeline XEX: začátky kroků z emulace, nástroje z dat dema (`DecisionSource.Program`), vzorky `SampleExtractor`
   s α = 1 (výstup POKEY bez horní propusti), tempo z průměrného kroku, MOD mono + stereo sdíleným kódem.
4. Výběr vstupu: `--input video|xex`, bez něj dotaz v konzoli; názvy `rythmizer-demo-<vstup>[-stereo].mod`,
   `timeline-<vstup>.csv`, `samples-<vstup>/`. Ověřovák porovnává každý MOD s jeho zdrojem: video MODy se zvukem
   videa, XEX MODy se zvukem emulátoru (Petr, 6. 12. 2026: osvědčeným emulátorům věřit víc než videu).
5. MD mapa programu vedle XEX (`Resources/rythmizer-at1-v2.md`), testy, README.

Stav 6. 12. 2026: body 1–5 hotové, necommitnuté. Zbývá jen to, co je v části „Otevřené“.

## Kalibrace a ověření (6. 12. 2026)

Postup: konzolový projekt ve scratchpadu zkompiloval `Atari/*.cs` přímo ze zdrojáků a vyrenderoval demo pro několik
hodnot VBI; Python skript porovnal začátky úderů, spektra a hlasitosti s nahrávkou atari800 a se zvukem videa.

| Měření | Výsledek |
|---|---|
| průměrný krok, VBI 0 / 590 / 592 / 593 cyklů | 108,722 / 111,457 / 111,4666 / 111,471 ms; atari800 111,46699 ms → **592** (1 cyklus ≈ 0,00475 ms) |
| začátky úderů emulátor × atari800 | σ 0,51 ms, max 1,7 ms; délky kroků po nástrojích do 0,37 ms |
| začátky úderů × video | emulátor σ 1,20 ms, atari800 σ 1,28 ms; oba o 0,025 % pomalejší než video |
| hlasitost nástrojů emulátor / atari800 | 0,95–1,03 mediánu |
| energie po oktávách (HHc, HHa, SN, BD) | do 12,8 kHz nejvýš 1,7 dB rozdíl, 12,8–20 kHz emulátor +6 dB (atari800 i video tam ubírají) |
| Verify, 4 MODy × libopenmpt a ModPlayer | vše prošlo; XEX: 1174 úderů, chybí 0, navíc 0, σ 0,51 ms |

Test `RythmizerDemoRendererTests.DefaultVbiCycles_ReproduceTheAtari800StepLength` hlídá, že 592 je nejbližší celé číslo.

## Pasti

- Nahrávka atari800 nezachytila začátek kroku 0; číslování kroků z ní je o 1 posunuté (ověřeno: 1178 z 1180 kroků
  sedí s pauzami dema až po posunu). Bez opravy srovnání po nástrojích míchá různé nástroje.
- Kontrola pauz v XEX: dolní propust rozmaže hranu zvuku o 0,73 ms na obě strany, proto se ticho kontroluje od 1 ms
  po začátku do 1 ms před dalším krokem. `HitAnalyzer` se díky oknu od −2 ms (kvůli videu) na pauzy nepouští.
- `$2002` je proměnná tempa; testovací program od `$2000` ji přepíše (test zpožďovací smyčky volá z `$3000`).
- V Debug buildu je emulace 10× pomalejší (JIT bez optimalizací, `AggressiveOptimization` nepomůže); testy proto
  sdílejí jeden běh dema (`RythmizerTestData`), celá sada trvá kolem 25 s.
- `IBus` je interní: NSubstitute potřebuje `InternalsVisibleTo DynamicProxyGenAssembly2` v hlavním projektu.
- FluentAssertions 7.2.2 záměrně: od verze 8 placená licence Xceed pro komerční použití.

## Otevřené

- Nelineární mix kanálů POKEY (atari800 má tabulku) se neemuluje; rozdíl hlasitostí nástrojů proti atari800 je do 5 %.
- Délky kroků se podle nástroje liší (109–114 ms), MOD hraje konstantní řádek 111,457 ms (σ začátků 0,51 ms).
