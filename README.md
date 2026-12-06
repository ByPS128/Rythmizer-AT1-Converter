# Rythmizer AT1 Converter

Cílem projektu je převést skladbu z dema bicího automatu **Rythmizer AT1** pro Atari 8-bit do formátu **Amiga MOD**,
v mono i stereo verzi. Důvodem je nostalgie po obou platformách a chuť vyzkoušet si vlastní dovednosti.

[![Rythmizer AT1 na Atari při přehrávání dema, značka ● ukazuje právě hraný nástroj](AtariDrumSynthDemo2AmigaMod/Resources/image-with-mark.jpg)](https://www.youtube.com/watch?v=4Qq564dmzYI)

[Video dema na YouTube](https://www.youtube.com/watch?v=4Qq564dmzYI)

Projekt stojí na třech výzvách:

1. **Video:** ze záznamu dema posbírat samply a sestavit playlist, tedy kdy hraje který nástroj.
2. **Program pro Atari:** vyčíst totéž přímo z aplikace: disassemblovat ji a vytáhnout z ní zvuky i playlist.
3. **Amiga MOD:** složit z toho funkční a rytmicky přesný MOD.

Projekt je plně funkční, ale především slouží ke zdokonalování v programování a uspokojuje chuť překonávat překážky
a nacházet funkční řešení.

## Ke stažení

- [rythmizer-demo-xex.mod](https://github.com/ByPS128/Rythmizer-AT1-Converter/raw/main/output/rythmizer-demo-xex.mod):
  mono, každý úder uprostřed jako na Atari
- [rythmizer-demo-xex-stereo.mod](https://github.com/ByPS128/Rythmizer-AT1-Converter/raw/main/output/rythmizer-demo-xex-stereo.mod):
  stereo, salvy bubnů střídavě vlevo a vpravo

Obě verze obsahují celé demo vyčtené z programu. Přehraje je třeba VLC, OpenMPT, foobar2000 nebo můj
[ModPlayer](https://github.com/ByPS128/ModPlayer).

## Jak to funguje

- **Z videa:** z obrazu se čte počítadlo kroků a značka hraného nástroje, ze zvuku přesné začátky úderů a samply.
- **Z programu:** XEX se rozbalí, z kódu 6502 se vyčte playlist dema a zvuk vyrobí vlastní emulátor v C# (6502,
  POKEY a časování PAL), sladěný s emulátorem atari800. Co je v programu na které adrese, popisuje
  [mapa paměti](AtariDrumSynthDemo2AmigaMod/Resources/rythmizer-at1-v2.md).
- **MOD:** samply se převzorkují pro Amigu, každý krok dema je jeden řádek MODu. Obě cesty se shodují: prvních
  1048 kroků z videa odpovídá datům v programu.

## Stereo: pravidla a jak je změnit

Všechno hraje uprostřed, jen salvy bubnů (aspoň 3 údery SNARE a TOM 1–3 za sebou) jdou střídavě vlevo a vpravo
a každá další salva začíná na opačné straně. Pravidla jsou definice `Stereo` na začátku
[Program.cs](AtariDrumSynthDemo2AmigaMod/Program.cs): uprav ji a spusť převod znovu.

## Spuštění

Potřeba je .NET 8 SDK a `ffmpeg` na PATH.

```
dotnet run --project AtariDrumSynthDemo2AmigaMod -- --input xex --out output
dotnet run --project AtariDrumSynthDemo2AmigaMod -- --input video --out output
dotnet run --project AtariDrumSynthDemo2AmigaMod.Verify
dotnet test AtariDrumSynthDemo2AmigaMod.Tests
```

Bez `--input` se převod zeptá, který vstup zpracovat. Ověření přehraje MODy přes libopenmpt a můj
[ModPlayer](https://github.com/ByPS128/ModPlayer) (jeho repo musí ležet vedle tohoto) a porovná je s originálem úder
po úderu.

## Zdroje

- **Rythmizer AT1** (Dave Munsie, Reeve Software 1986):
  [Atarimania](https://atarimania.com/utility-atari-400-800-xl-xe-rhythmizer_33129.html)
- **Program XEX:** [Atarionline.pl](https://atarionline.pl/v01/index.php?ct=utils&sub=3.%20Muzyka&tg=Rythmizer%20AT1),
  soubor [Rythmizer AT1 (v2).xex](https://atarionline.pl/utils/3.%20Muzyka/Rythmizer%20AT1/Rythmizer%20AT1%20%28v2%29.xex)
- **Záznam dema:** [drum synth demo for Atari 8-bit](https://www.youtube.com/watch?v=4Qq564dmzYI) od
  [s2325](https://www.youtube.com/@s2325) na YouTube

Práva k programu i k záznamu patří jejich autorům.
