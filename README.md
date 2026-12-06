# Rythmizer AT1 Converter

Solution `AtariDrumSynthDemo2AmigaMod.sln`. Převádí demo atarijního bicího automatu **Rythmizer** (Munsie 1986, režim
DEMONSTRATION) na **Amiga MOD** (ProTracker M.K., 4 kanály) s vyříznutými vzorky. MOD hraje stejné údery ve stejném
čase jako Atari.

Je to jednoúčelový nástroj pro jednu píseň, ale uvnitř je kus poctivé techniky ze dvou světů. K písni vedou dvě
nezávislé cesty a obě se potkají ve stejném výsledku: prvních 1048 kroků z videa se krok po kroku shoduje s daty dema
v kódu programu.

- **Z videa:** OCR počítadla kroků proti písmu z ROM Atari, značky hraných nástrojů z obrazu, začátky úderů ze zvuku,
  klasifikace nástroje podle spektra a obálky, zpětná inverze horní propusti záznamu na původní výstup POKEY.
- **Z programu:** rozbalení bootovacího obrazu kazety bez emulátoru, rozbor strojového kódu 6502 podle vzorů a vlastní
  emulátor v C# (procesor 6502 s přesnými cykly, POKEY po cyklech, časování PAL s DMA ANTICu), kalibrovaný
  a ověřený proti emulátoru atari800.
- **Na straně Amigy:** převzorkování Kaiserovým filtrem na notu, kterou Paula přehraje spolehlivě, tempo ProTrackeru
  na 0,02 % přesně, stereo podle pravidel v kódu a ověření renderem ve dvou přehrávačích (libopenmpt a ModPlayer)
  úder po úderu.

Vstupy jsou dva:

| Vstup | Zdroj | Odkud se bere demo a zvuk |
|---|---|---|
| `video` | záznam obrazovky se zvukem `Resources/demo-song.mp4` | kroky a značky z obrazu, údery ze zvuku videa (1048 kroků, video končí dřív) |
| `xex` | samotný program `Resources/rythmizer-at1-v2.xex` | data dema z kódu programu (1246 kroků), zvuk z vlastního emulátoru 6502 + POKEY |

Mapa souboru a paměti programu: [Resources/rythmizer-at1-v2.md](AtariDrumSynthDemo2AmigaMod/Resources/rythmizer-at1-v2.md).

Pro každý vstup vznikají dvě verze (`<vstup>` = `video`, nebo `xex`):

| Soubor | Co to je |
|---|---|
| `rythmizer-demo-<vstup>.mod` | věrná mono verze: každý úder uprostřed, jako na Atari |
| `rythmizer-demo-<vstup>-stereo.mod` | stereo úprava: vše uprostřed, salvy bubnů střídavě vlevo a vpravo (pravidla níže) |

## Spuštění

Potřeba: .NET 8 SDK a `ffmpeg` na PATH (zvuk videa a ověření s knihovnou libopenmpt, build z gyan.dev ji má).

```
dotnet run --project AtariDrumSynthDemo2AmigaMod -- --input xex --out output
dotnet run --project AtariDrumSynthDemo2AmigaMod -- --input video --out output
dotnet run --project AtariDrumSynthDemo2AmigaMod.Verify
```

Přehrání MODu: VLC, OpenMPT, foobar2000, XMPlay a podobně. Windows Media Player formát MOD neumí a Windows navíc
příponu `.mod` registruje jako video MPEG z videokamer (`video/mpeg`).

Bez `--input` se aplikace v konzoli zeptá, který vstup zpracovat. Převod zapíše do `output/` oba MODy,
`timeline-<vstup>.csv` (co hraje v kterém kroku a proč) a `samples-<vstup>/*.wav` (vzorky přesně tak, jak jsou
v MODu). Parametry vypíše `--help` (jiné video nebo XEX, ffmpeg, nota vzorků). V Debug buildu trvá emulace dema
kolem 17 s, v Release 2 s.

Ověření (`AtariDrumSynthDemo2AmigaMod.Verify`) přehraje MODy přes **libopenmpt** (přesná emulace ProTrackeru)
a přes **ModPlayer** ze sousedního repa `..\ModPlayer` a každý úder porovná s originálem, ze kterého MOD vznikl:
video MODy se zvukem videa, XEX MODy se zvukem emulátoru. Bez parametrů ověří každý vstup, jehož MOD v `output/` je.
Do `output/verify/` zapíše WAV k poslechu: `ab-*.wav` vlevo originál, vpravo MOD; `stereo-*.wav` samotnou stereo
verzi.

## Jak převod ze vstupu XEX funguje

1. **Rozbalení:** XEX obsahuje bootovací obraz kazety; převod bez emulátoru udělá totéž co Atari (přesun na `$0700`,
   zavaděč rozmístí 17 bloků) a najde start programu `$2540`.
2. **Rozbor kódu:** podle vzorů strojového kódu najde data dema (`$2E5D`), dispečer nástrojů, smyčku čekání na
   klávesu a místo, kde PLAY čte další krok. Jiná verze programu skončí chybou s popisem, co chybí.
3. **Emulátor** (`Atari/`): procesor 6502 s přesnými cykly, POKEY po cyklech (polynomy, děliče, 64/15 kHz
   a 1,79 MHz, dolní propust před 44,1 kHz), časování PAL po řádcích s DMA ANTICu podle display listu. Obsluhu VBI
   v OS nahrazuje spotřeba 592 cyklů za snímek, kalibrovaná na emulátor atari800: průměrný krok 111,467 ms. Po půl
   sekundě se „stiskne“ D a zaznamenají se přesné začátky všech kroků.
4. **Ověření proti atari800** (6. 12. 2026): začátky úderů σ 0,51 ms, poměr hlasitostí nástrojů v rozmezí ±5 %,
   energie po oktávách do 12,8 kHz nejvýš o 1,7 dB jinak (měřeno u HH CLOSED, HH ACCENT, SNARE, BASS DRUM). Nad
   12,8 kHz má emulátor o 6 dB víc výšek; vzorky na notě A-3 je stejně ořezávají na 13,3 kHz.
5. **Vzorky a MOD:** stejně jako u videa (body 4 a 5 níže), jen bez inverze horní propusti, protože výstup emulátoru
   ji nemá.

## Jak převod ze vstupu video funguje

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

## Stereo: pravidla a jak je změnit

Atari hrálo mono, Amiga má levé a pravé kanály. Pravidla dohodnutá 6. 12. 2026 po poslechu:

- Všechno hraje uprostřed: oba kanály na 45 (stejný výkon jako 64 z jedné strany). BASS DRUM vždy.
- Výjimka jsou salvy bubnů: aspoň 3 kroky za sebou jen ze SNARE a TOM 1–3 (bubny se v salvě smějí měnit, pauza
  nebo jiný nástroj salvu ukončí). V salvě jdou liché údery zcela vlevo, sudé zcela vpravo, další salva naopak
  (začíná vpravo). Samotný buben nebo dvojice bubnů v rytmu zůstává uprostřed. V demu z XEX je takových salv 11
  (121 úderů).

Pravidla jsou definice na začátku `AtariDrumSynthDemo2AmigaMod/Program.cs`. Uprav ji, spusť převod znovu
(`dotnet run` projekt přeloží sám) a výsledek ověř přes `AtariDrumSynthDemo2AmigaMod.Verify`. Mono verze se nemění.

```csharp
internal static readonly StereoRules Stereo = new(
    SalvoInstruments: new HashSet<RythmizerInstrument>
    {
        RythmizerInstrument.Snare, RythmizerInstrument.Tom1, RythmizerInstrument.Tom2, RythmizerInstrument.Tom3
    },
    MinimumSalvoLength: 3,          // od kolika úderů za sebou je to salva
    SalvoWidth: 1.0,                // 1 = zcela vlevo a vpravo, 0,5 = napůl
    FirstSalvoStartsLeft: true,     // lichý úder první salvy vlevo
    NextSalvoStartsOpposite: true,  // další salva naopak
    Positions: new Dictionary<RythmizerInstrument, double>());  // údery mimo salvu, chybějící = střed
```

Například `Positions: new Dictionary<RythmizerInstrument, double> { [RythmizerInstrument.HhClosed] = -0.3 }` posune
zavřený hi-hat kousek doleva (−1 = zcela vlevo, +1 = zcela vpravo). Nesmyslné hodnoty (šířka nad 1, poloha mimo
±1, salva kratší než 1 úder) převod hned na začátku odmítne s popisem chyby.

Panoramu na notu (8xx) ProTracker na Amize ani ModPlayer neumí, proto poloha vzniká hlasitostí úderu v levém
a pravém kanálu (Cxx).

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
| `AtariDrumSynthDemo2AmigaMod` | převod (Atari, Video, Timeline, Audio, Classification, Samples, Mod, Output, Conversion) |
| `AtariDrumSynthDemo2AmigaMod.Verify` | ověření renderem přes libopenmpt a ModPlayer (ProjectReference `..\..\ModPlayer\src\ModPlayer\ModPlayer.csproj`, sousední repo `..\ModPlayer`) |
| `AtariDrumSynthDemo2AmigaMod.Tests` | unit testy (xUnit, FluentAssertions, NSubstitute): `dotnet test AtariDrumSynthDemo2AmigaMod.Tests` |

## Zdroje

- **Program:** Rhythmizer (na obrazovce „Rythmizer AT1“) pro Atari 8-bit, programátor Dave Munsie, vydala Reeve
  Software v roce 1986 ([Atarimania](https://atarimania.com/utility-atari-400-800-xl-xe-rhythmizer_33129.html)).
- **Záznam dema** (`Resources/demo-song.mp4`): video „drum synth demo for Atari 8-bit“ od autora
  [s2325](https://www.youtube.com/@s2325) na YouTube, <https://www.youtube.com/watch?v=4Qq564dmzYI> (odkaz je
  i v metadatech souboru). `Resources/demo-song.mp3` je převod jeho zvuku.
- **Program** (`Resources/rythmizer-at1-v2.xex`): Rythmizer AT1 na
  [Atarionline.pl](https://atarionline.pl/v01/index.php?ct=utils&sub=3.%20Muzyka&tg=Rythmizer%20AT1#Rythmizer%20AT1);
  soubor je bajtově shodný se souborem 2 kazetové verze (`.cas`).

Práva k programu i k záznamu patří jejich autorům; tady slouží jako podklad k převodu.

`Program2.cs` je starší pokus (pevná mřížka kroků), nikde se nevolá. Podrobná měření, rozhodnutí a jejich důvody:
[docs/plans/mod-export.md](docs/plans/mod-export.md) (video) a [docs/plans/xex-input.md](docs/plans/xex-input.md) (XEX).
