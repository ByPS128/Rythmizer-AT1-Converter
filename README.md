# Rythmizer AT1 Converter

Solution `AtariDrumSynthDemo2AmigaMod.sln`. Převádí demo atarijního bicího automatu **Rythmizer** (Munsie 1986, režim DEMONSTRATION) ze záznamu obrazovky se
zvukem (`AtariDrumSynthDemo2AmigaMod/Resources/demo-song.mp4`) na **Amiga MOD** (ProTracker M.K.) s vyříznutými
vzorky. MOD hraje stejné údery ve stejném čase jako Atari.

Vznikají dvě verze:

| Soubor | Co to je |
|---|---|
| `rythmizer-demo.mod` | věrná mono verze: každý úder uprostřed, jako na Atari |
| `rythmizer-demo-stereo.mod` | stereo úprava: rytmus uprostřed, přechody se rozjíždějí doleva a doprava (pravidla níže) |

## Spuštění

Potřeba: .NET 8 SDK a `ffmpeg` na PATH (pro ověření s knihovnou libopenmpt, build z gyan.dev ji má).

```
dotnet run --project AtariDrumSynthDemo2AmigaMod -- --out output
dotnet run --project AtariDrumSynthDemo2AmigaMod.Verify
```

Převod zapíše do `output/` oba MODy, `timeline.csv` (co hraje v kterém kroku a proč) a `samples/*.wav` (vzorky
přesně tak, jak jsou v MODu). Parametry vypíše `--help` (jiné video, ffmpeg, nota vzorků).

Ověření (`AtariDrumSynthDemo2AmigaMod.Verify`) přehraje oba MODy přes **libopenmpt** (přesná emulace ProTrackeru)
a přes **ModPlayer** ze sousedního repa `..\ModPlayer` a každý úder porovná s originálem. Do `output/verify/` zapíše
WAV k poslechu: `ab-*.wav` vlevo originál, vpravo MOD; `stereo-*.wav` samotnou stereo verzi.

## Jak převod funguje

1. **Video:** v každém snímku se čte značka `●` u řádku nástroje (buňka x=32, y=32+8k) a počítadlo STEP NUMBER
   (5 číslic v inverzním písmu, porovnání s číslicemi ROM fontu Atari). Krok začíná, když počítadlo přičte.
2. **Zvuk:** mřížka kroků se zpřesní ze začátků úderů ve zvuku (krok dema 111,439 ms, konstantní, není vázaný na
   snímky). V každém kroku se najde úder (zvuky se nepřekrývají, každý je kratší než krok).
3. **Nástroj v kroku:** spolehlivá značka (nově rozsvícená v kroku) rozhoduje; krátké zvuky (BASS DRUM, HH, WOOD
   BLOCK) ale svítí méně než dva snímky Atari a video je mine, tam rozhoduje klasifikace zvuku natrénovaná na krocích
   se spolehlivou značkou.
4. **Vzorky:** pro každý nástroj nejtypičtější úder (medoid), převedený zpět na výstup POKEY (záznam prošel horní
   propustí s časovou konstantou ~158 ms; inverze vrátí unipolární pulsy). Převzorkování na notu A-3 (perioda 127,
   27 928 Hz na PAL), společné měřítko hlasitosti, první slovo vzorku tiché (konvence ProTrackeru).
5. **MOD:** krok = řádek, rychlost 7 a BPM 157 (řádek 111,457 ms, za píseň +18 ms), noty v kanálech 1 (vlevo)
   a 2 (vpravo) s hlasitostí podle polohy (Cxx), rychlost a BPM v kanálech 3 a 4.

### Stereo pravidla (dohodnuto 6. 12. 2026)

- Rytmus (HH, BASS DRUM, WOOD BLOCK, SNARE a CLAPS v rytmu) uprostřed: oba kanály na 45 (stejný výkon jako 64 z jedné
  strany).
- Přechod = aspoň 3 kroky za sebou jen ze SNARE, TOM 1–3, CLAPS. Salva = v přechodu aspoň 4× stejný úder: přejezd
  přes celou šířku, první zprava doleva, další zleva doprava, střídavě. Ostatní údery přechodu střídavě vlevo
  a vpravo.
- Tomy mimo přechod na místě soupravy: TOM 1 vlevo, TOM 2 uprostřed, TOM 3 vpravo (poloha ±0,6).

Panoramu na notu (8xx) ProTracker na Amize ani ModPlayer neumí, proto poloha vzniká hlasitostí úderu v levém
a pravém kanálu.

## Známé rozdíly přehrávačů (vlastnosti přehrávačů, ne MODu)

- **ModPlayer** (od opravy v [PR 1](https://github.com/ByPS128/ModPlayer/pull/1)): tempo počítá jako 2,5 / BPM s bez
  kvantování časovače CIA, proti ProTrackeru +0,0075 % (za píseň asi +27 ms proti originálu). Krok ve vzorku ořezává
  na celé číslo (10 bitů zlomku), vzorky periody 127 proto hrají o 0,076 % pomaleji. `StereoPan` je oddělení kanálů
  0 až 100 (100 = plné stereo Amigy jako režim `Stereo`). Starší verze ModPlayeru hrála o 1,27 % pomaleji, vzorky
  o 1,01 % pomaleji a `StereoPan` pod 100 dávala mono.
- **libopenmpt** (přes ffmpeg) ve výchozím nastavení stereo MODu zúží; polohy drží, jen užší.

## Projekty

| Projekt | Obsah |
|---|---|
| `AtariDrumSynthDemo2AmigaMod` | převod (Video, Timeline, Audio, Classification, Samples, Mod, Output) |
| `AtariDrumSynthDemo2AmigaMod.Verify` | ověření renderem přes libopenmpt a ModPlayer (ProjectReference `..\..\ModPlayer\src\ModPlayer\ModPlayer.csproj`, sousední repo `..\ModPlayer`) |
| `AtariDrumSynthDemo2AmigaMod.Tests` | unit testy (xUnit): `dotnet test AtariDrumSynthDemo2AmigaMod.Tests` |

## Zdroje

- **Program:** Rhythmizer (na obrazovce „Rythmizer AT1“) pro Atari 8-bit, programátor Dave Munsie, vydala Reeve
  Software v roce 1986 ([Atarimania](https://atarimania.com/utility-atari-400-800-xl-xe-rhythmizer_33129.html)).
- **Záznam dema** (`Resources/demo-song.mp4`): video „drum synth demo for Atari 8-bit“ od autora
  [s2325](https://www.youtube.com/@s2325) na YouTube, <https://www.youtube.com/watch?v=4Qq564dmzYI> (odkaz je
  i v metadatech souboru). `Resources/demo-song.mp3` je převod jeho zvuku.

Práva k programu i k záznamu patří jejich autorům; tady slouží jako podklad k převodu.

`Program2.cs` je starší pokus (pevná mřížka kroků), nikde se nevolá. Podrobná měření, rozhodnutí a jejich důvody:
[docs/plans/mod-export.md](docs/plans/mod-export.md).
