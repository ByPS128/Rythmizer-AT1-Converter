# Rythmizer AT1 (v2): mapa souboru a paměti

`rythmizer-at1-v2.xex` (6333 B, MD5 `612129f8ad1cfd7544c52cfb6e455ab1`) je program Rythmizer AT1 (Dave Munsie,
Reeve Software 1986) převedený z kazety do binárního souboru DOSu. Obsahuje beze změny bootovací obraz kazety a malý
kód, který ho přesune tam, kam by ho nahrál OS z kazety. Všechny adresy jsou hexadecimálně, ověřené disassemblerem
a během v emulátoru; kód, který z nich čte (`Atari/RythmizerImage.cs`, `Atari/RythmizerProgram.cs`), si každou
adresu najde vzorem strojového kódu, takže jiná verze programu skončí srozumitelnou chybou.

## 1. Soubor XEX

| Offset v souboru | Segment | Obsah |
|---|---|---|
| 0–1 | | hlavička `FF FF` |
| 2–6277 | `$2A80–$42FF` | bootovací obraz kazety (25 stránek), hlavička segmentu 2–5, data 6–6277 |
| 6278–6279 | | opakovaná hlavička `FF FF` |
| 6280–6326 | `$4300–$432A` | přesouvací kód, data 6284–6326 |
| 6327–6332 | `$02E0–$02E1` | RUNAD = `$4300`, data 6331–6332 |

Přesouvací kód na `$4300`: zkopíruje `$19` stránek z `$2A80` na `$0700`, zavolá `JSR $0706` (zavaděč), `JSR $1880`
a skočí `JMP ($000A)` (DOSVEC). Ze zavaděče se ale už nevrátí, viz níže.

Převod adresy v bootovacím obrazu na offset v souboru: `offset = 6 + (adresa − $0700)`.

## 2. Bootovací obraz (`$0700`) a zavaděč

Hlavička obrazu `11 31 00 07 80 18`: příznak, počet bloků `$31`, nahrává se na `$0700`, init `$1880`.

Zavaděč `$0706–$0796`:
1. Nastaví INITAD (`$02E2`) na `$06FF` (`RTS`) a ukazatel tabulky záznamů `$80/$81` = `$079F`.
2. Pro každý ze 17 záznamů (počet je první bajt hlavičky `$0700` = `$11`, smyčka `INX / CPX $0700`) zkopíruje blok
   **odzadu** ze zdroje na cíl a zdroj vynuluje.
3. `COLDST` = 0, `BOOT?` = 3, `CASINI` a `DOSINI` = `$06FF`, `JSR $B800` (obrazovka nahrávání), `JMP $2540` (start).

Tabulka záznamů `$079F–$0804` (offset 165), 6 B na záznam: délka, konec cíle, konec zdroje (little-endian).

| Záznam | Délka | Zdroj | Cíl | Co to je |
|---|---|---|---|---|
| 0 | 2 | `$1F33` | `$02E0` | RUNAD = `$2540` |
| 1 | 2 | `$1F35` | `$02E2` | INITAD = `$B800` |
| 2 | 1008 | `$1B43–$1F32` | `$B800–$BBEF` | obrazovka nahrávání (na `$B800` nastaví SDLST = `$B810`, COLOR2 = `$90`) |
| 3 | 4913 | `$0805–$1B35` | `$200B–$333B` | program, obrazovka a demo |
| 4–16 | po 1 | `$1B36`, `$1B37` … `$1B42` | `$2020` | 13× bajt `$20` na totéž místo (zbytek po balení) |

Převod adresy programu na offset v souboru: `offset = 267 + (adresa − $200B)` (záznam 3, zdroj `$0805`).

## 3. Paměť programu za běhu

### 3.1 Proměnné `$2000–$200A`

| Adresa | Význam |
|---|---|
| `$2000` | počítadlo průchodů zvukové rutiny (8 až 0) |
| `$2001` | průběžná výška tónu v rutině (AUDF2) |
| `$2002` | tempo: počet vnějších průchodů zpožďovací smyčky (start 7, demo 8) |
| `$2003` | poslední klávesa |
| `$2004` | zapisovaný znak (jméno souboru) |
| `$2005` | tón snare, počáteční AUDF2 (start `$16`, demo `$18`) |
| `$2006` | výška snare, AUDF1 (demo 1) |
| `$2007` | pozice ve jménu souboru |
| `$2009` | příznak „nahráno“ |
| `$200A` | příznak dema (1 = přehrávají se data dema) |
| `$CC/$CD` | ukazatel na právě hraný krok (demo `$2E5D`, vlastní záznam `$333C`) |

### 3.2 Obrazovka `$200B–$24F1` (24 řádků × 40 B, ATASCII v kódu obrazovky)

| Adresa | Řádek | Obsah |
|---|---|---|
| `$200B` | 0 | titulek |
| `$2033`, `$205B` … `$2173` | 1–9 | nástroje; značka ● (`$54`) se kreslí do sloupce 3 (`$2036`, `$205E` …) |
| `$219B` | 10 | `*>SKIP A BEAT` |
| `$22DB` | 18 | `STEP NUMBER`, číslice počítadla `$22EB–$22EF` (inverzní `$90–$99`) |
| `$23A3` | 22 | copyright (Munsie) |
| `$23CB`, `$23F3` | mimo | text režimu RECORD, PLAY |
| `$241B`, `$2443`, `$246B`, `$2493` | mimo | hlášky LOAD, SAVE, chyba disku, soubor nenalezen |
| `$24BB–$24C4` | mimo | jméno souboru |

Texty „mimo“ leží za 24 řádky obrazovky; program je ukáže tak, že přepíše adresu LMS řádku 19 (`$252F/$2530`)
nebo 21 (`$2535/$2536`) v display listu.

### 3.3 Display list `$24F2`

3× `$70` (8 prázdných řádků), 24× `$42 lo hi` (mód 2 s LMS na každém řádku), `$41 $F2 $24` (JVB). DMA: normální
šířka (SDMCTL `$22` z OS), ANTIC si za snímek vezme 11 526 cyklů z 35 568.

### 3.4 Kód

| Adresa | Rutina |
|---|---|
| `$2540` | start: inicializace, obrazovka, display list |
| `$25D8` | režim RECORD |
| `$25F0` | čekání na klávesu: `LDA #$FF / STA CH / LDA CH ($25F5) / CMP #$FF / BEQ $25F5` |
| `$25FC…` | dispečer kláves v RECORD (tabulka kláves níže) |
| `$26AE` | klávesa D: `$200A` = 1, `JSR $2A01`, tempo 8, výška snare 1, tón snare `$18`, `JSR $2B67`, `JMP $2A3F` |
| `$271E` | zpožďovací smyčka: `$2002` × 256 × (`INY / CPY #0 / BNE`), při tempu 8 přesně 14 409 cyklů včetně RTS |
| `$2A01` | ukazatel `$CC/$CD` na data: demo `$2E5D`, nebo vlastní záznam `$333C` |
| `$2A18` | uložení kroku při nahrávání |
| `$2A3F` | režim PLAY |
| `$2A58` | `LDY #0 / LDA ($CC),Y` (`$2A5A`): čtení kroku = začátek kroku; za ním dispečer `CMP #klávesa / BNE / JSR rutina / JMP` |
| `$2AC9` | po kroku: `JSR $2B79` (počítadlo +1), ukazatel +1, test kláves |
| `$2B67` / `$2B79` | počítadlo kroků na nulu / +1 |
| `$2BB6–$2C4D` | volání CIO (disk) |
| `$2C4E–$2E46` | jméno souboru, uložení a nahrání záznamu |
| `$2DCA` | obsluha kláves s CTRL |
| `$2E47`, `$2E52` | změna výšky snare |

### 3.5 Klávesy a nástroje

Kódy jsou hodnoty registru CH (`$02FC`). Stejné kódy jsou bajty dat dema.

| Kód | Klávesa | Rutina | Značka | Nástroj (řádek) |
|---|---|---|---|---|
| `$1F` | 1 | `$26CE` | `$2036` | HH CLOSED (1) |
| `$1E` | 2 | `$2798` | `$205E` | HH ACCENT (2) |
| `$1A` | 3 | `$2571` | `$2086` | SNARE (3) |
| `$21` | mezerník | `$272E` | `$20AE` | BASS DRUM (4) |
| `$18` | 4 | `$28D2` | `$20D6` | TOM 1 (5) |
| `$1D` | 5 | `$2937` | `$20FE` | TOM 2 (6) |
| `$1B` | 6 | `$299C` | `$2126` | TOM 3 (7) |
| `$33` | 7 | `$2844` | `$214E` | WOOD BLOCK (8) |
| `$35` | 8 | `$27F3` | `$2176` | CLAPS (9) |
| `$07` | * | `$2895` | žádná | SKIP A BEAT (pauza) |
| `$1C` | ESC | `$2A30` | | jen v dispečeru RECORD |
| `$3A` | D | `$26AE` | | DEMONSTRATION |

### 3.6 Zvukové rutiny

Každá rutina rozsvítí značku (`LDA #$54 / STA značka`) a projde 9× (`$2000` = 8 … 0) zpožďovací smyčku. V aktivních
průchodech zapisuje POKEY podle tabulky, v ostatních AUDC1 = AUDC2 = 0 a značku zhasne. Krok tak trvá 9 smyček plus
kód rutiny, podle nástroje 109–114 ms (průměr dema 111,467 ms v PAL).

| Nástroj | Úvod | Aktivní průchody | Zápisy v průchodu n |
|---|---|---|---|
| HH CLOSED | AUDCTL 0 | n ≥ 6 | AUDF1 0, AUDC1 `$7C+n` (poly17, hlasitost 4–2), AUDC2 `$A1` (čistý tón 1), AUDF2 8 |
| HH ACCENT | AUDCTL 0 | n ≥ 1 | AUDF1 0, AUDC1 `$80+n` (poly17, 8–1), AUDC2 `$A1`, AUDF2 8 |
| SNARE | AUDCTL 1 (15 kHz), cvaknutí AUDC2 `$1F`, AUDC1 `$1B` (volume only), AUDF1 = `$2006`, AUDC2 0 | všechny | AUDC1 `$80+n`, AUDF1 `$2006`, AUDF2 = `$2005` + 2, + 4 …, AUDC2 `$A1+n` |
| BASS DRUM | AUDCTL 1, cvaknutí jako snare, AUDF1 2, AUDC2 0 | n ≥ 7 | AUDC1 `$85`, AUDF2 `$4A` + `$12`, + `$24`, AUDC2 `$AC` (čistý tón 12) |
| TOM 1 / 2 / 3 | AUDCTL 1, cvaknutí AUDC2 `$1F`, AUDF1 1, AUDC2 0 | n ≥ 4 / 3 / 2 | AUDC1 `$7F+n`, AUDF2 = `$1F` / `$2E` / `$38` + 4, + 8 …, AUDC2 `$A3+n` |
| WOOD BLOCK | AUDCTL 0 | n ≥ 6 | AUDC1 = AUDC2 = `$7D+n` (poly17, 5–3), AUDF1 7, AUDF2 `$14` |
| CLAPS | AUDCTL 0 | n ≥ 1 | AUDC1 `$80+n`, AUDF1 `$12`, AUDF2 `$1E`; místo AUDC2 zapisuje na `$D5EB` (chyba v programu, kanál 2 mlčí; `$D5xx` je řízení cartridge, na stroji bez ní bez účinku) |
| SKIP A BEAT | AUDC1 = AUDC2 = 0 | žádné | 9 tichých průchodů, v n ≥ 6 navíc AUDCTL 0 |

## 4. Demo `$2E5D–$333A`

Jeden bajt na krok = kód klávesy z tabulky 3.5, ukončené bajtem `$64` na `$333B` (offset 5179). Demo má 1246 kroků
(offset 3933–5178): HH CLOSED 298, HH ACCENT 35, SNARE 170, BASS DRUM 359, TOM 1 58, TOM 2 50, TOM 3 56, WOOD BLOCK
104, CLAPS 44, pauz 72. Prvních 1048 kroků je totožných s osou kroků, kterou převod vyčetl z videa (video končí dřív).
Konec pozná dispečer PLAY podle toho, že bajt není žádná klávesa (`$2AC0`): vrátí ukazatel na začátek (`JSR $2A01`),
vynuluje počítadlo (`JSR $2B67`) a hraje znovu.

Za demem od `$333C` je místo pro vlastní záznam (RECORD).
