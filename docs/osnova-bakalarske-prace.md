# Osnova bakalářské práce

## Název a zaměření

**Procedural Generation of Computer Game Maps**

Schválený anglický název práce. Text práce je v angličtině; tato pracovní osnova zůstává česky.

Cílem je navrhnout, implementovat a vyhodnotit webový demonstrátor WFC pro dvourozměrné mapy. Aplikace propojuje editor vstupu, odvození a ruční úpravu pravidel, generování po blocích, vysvětlení průběhu řešení a reprodukovatelné experimenty. Hlavním odborným přínosem práce má být doložená správnost implementace a srovnání vybraných variant za stejných podmínek. Samotný počet obrazovek nebo funkcí není výzkumným výsledkem.

Práce používá dlaždicový model se čtyřokolím. Neimplementuje model překrývajících se vzorů a nenavrhuje nový obecný řešič omezení. Lokálně přípustná mapa nemusí být globálně průchodná, esteticky kvalitní ani vhodná jako herní úroveň.

Tato osnova odpovídá implementaci algoritmu verze **2.0** v C# / .NET 10 a Blazoru Interactive Server. Níže uvedené experimenty jsou metodickým plánem. Funkční kontrola aplikace ani rychlý běh s jedním seedem nenahrazují finální měření pro práci.

Jako výchozí podklad je archivován [pilot s 30 seedy a rozměrem 20 × 20](experiments/README.md): 1 710 běhů, z toho 1 620 WFC běhů bez porušení sousednosti. Coast a River poskytují totožná nesměrová pravidla a všech 180 párových výstupů v tomto režimu je shodných. Jde o počet spuštění, nikoli odlišných map; v nesměrovém režimu jsou zastoupeny dvě různé sady pravidel. Dvojice zůstává jako demonstrace informace ztracené při odvození nesměrových pravidel.

Dne 1. prosince 2026 navázaly dvě dokončené studie. Experiment obnovy obsahuje 810 spuštění pro 90 úloh určených třemi vzory a třiceti seedy, tři politiky obnovy a tři časová opakování. Restart dokončil 57/90 úloh, oba limity backtrackingu 90/90. Studie hranic obsahuje 1 620 běhů při rozměrech 40 × 40 a 60 × 60, třech trasách a všech režimech pravidel. Dokončeno bylo 1 575 běhů; zkontrolováno bylo 254 440 meziblokových dvojic bez porušení pravidel a nebyla změněna žádná publikovaná dlaždice. Neúspěchy se vyskytly u směrových Coast a River při odloženém požadavku na blok v počátku. Přesné vstupy, raw data, souhrny, hashe zdrojů a reprodukční příkazy jsou v dokumentaci experimentů. Data zůstávají na přání autora lokální a nezveřejněná; trvalý identifikátor lze doplnit až po skutečném publikování.

## Výzkumné otázky

| Označení | Otázka | Způsob ověření |
| --- | --- | --- |
| VO1 | Zachovává implementace pravidla sousednosti uvnitř bloků i mezi nimi a nemění již vygenerované buňky? | Nezávislá kontrola dvojic, testy všech čtyř hran, záporných souřadnic, obklopeného bloku a neřešitelné hranice. |
| VO2 | Jak směrová a vážená pravidla oproti nesměrovým pravidlům ovlivňují dokončení a strukturu map? | Shodné vzory a seedy; podíly dlaždic, počet oblastí stejného typu, velikost největší oblasti, porušení sousednosti. |
| VO3 | Dokáže backtracking při selhání volby obnovit řešení v dostupném rozpočtu a jaké jsou jeho náklady? | Oddělená studie obnovy na třech pevných vzorech, třiceti seedech, limitech 10 a 100 návratů a osmi pokusech na blok; srovnání dokončení, času a alokací se samotným restartem. |
| Podpůrná kontrola | Lze výsledek zopakovat po uložení projektu a vysvětlit konkrétní kolaps, propagaci a rozpor? | Obnova původního receptu i po následné editaci vstupu; shodná trasa průzkumu; kontrola diagnostické stopy a uživatelské scénáře. |

VO1–VO3 tvoří tři výzkumné otázky použité v anglickém textu. Podpůrné kontroly propojují algoritmickou část s návrhem aplikace; bez uživatelské studie nelze tvrdit, že rozhraní prokazatelně zlepšuje výuku.

## Stav textu a rozsah po oponentském průchodu, 2. prosince 2026

Aktuální DOCX po doplnění studijních předvoleb má **31 fyzických stran: 4 strany úvodních náležitostí, 23 stran hlavního textu, 1 stranu literatury a 3 strany přílohy A**. Kapitoly 1–5 jsou napsané; kapitoly 6–8 zbývají. Příloha obsahuje skutečné výsledky, ale nenahrazuje jejich vyhodnocení v hlavním textu.

[Metodika FIM platná od září 2025](https://www.uhk.cz/file/edee/fakulta-informatiky-a-managementu/uredni-deska/vnitrni-predpisy/metodicke-pokyny-pro-vypracovani-bakalarskych-a-diplomovych-praci.pdf) doporučuje 35–45 stran od úvodu po závěr, bez úvodních náležitostí, literatury a příloh. Do tohoto rozmezí zbývá přibližně **12–22 stran**. Následující rozpočet 14–18 stran dává smysluplný výsledný rozsah zhruba **37–41 stran hlavního textu**. Nejde o povinnost zaplnit určitý počet stran.

| Kapitola | Nynější stav / rozpočet |
| --- | --- |
| 1. Introduction | Napsáno, 2 strany |
| 2. Theoretical Background | Napsáno, 5 stran |
| 3. Problem and Requirements Analysis | Napsáno, 5 stran |
| 4. Application Design | Napsáno, 6 stran |
| 5. Implementation | Napsáno, 5 stran |
| 6. Testing | Dopsat 9–11 stran |
| 7. Discussion of Results | Dopsat 4–5 stran |
| 8. Conclusion | Dopsat 1–2 strany |

Podrobný redakční posudek je v `Thesis-Review-and-Completion-Plan.docx`. Srovnává tři práce FIM a všech šest veřejných posudků: Flégl 2024 (vedoucí/oponent B/B), Voleský 2025 (A/B), Klasna 2025 (B/B). Jde o navržené známky z posudků, nikoli ověřené známky z obhajob. Tyto práce slouží jako redakční měřítko; odborné argumenty v práci vycházejí z vědeckých zdrojů.

## Struktura odpovídající současnému textu

### 1. Introduction

Motivace: rozdíl mezi lokálně přípustnou mapou a vlastností důležitou pro hru. V oddílu **1.1 Aims and method** jsou explicitně označeny RQ1–RQ3 (stejné otázky jako VO1–VO3 výše), cíl implementace a omezený vlastní přínos. Tři režimy jsou varianty jednoho řešiče, nikoli tři nové algoritmy. Podrobná informace o AI zůstává pod prohlášením; metodika obsahuje jen krátký odkaz.

### 2. Theoretical Background

**2.1 Tile models and constraint propagation:** proměnné a domény, oboustranná přípustnost kontaktu, dlaždicový a překrývající se model, rozdíl mezi lokální konzistencí a úplným řešením.

**2.2 Rule modes and the River example:** jednotné názvy undirected, directional, weighted a mapování na označení v UI. Ukázka River vysvětluje zachování směru a ztrátu informace u nesměrových pravidel.

**2.3 Weights and clustering:** podmíněné četnosti sousedů, součin vah při více pevných sousedech, normalizace a zesilování shluků. Podíl ve vzoru není závazný podíl ve výstupu.

**2.4 Cell selection and recovery:** právě tři strategie Entropy, Random a Sequential; různé skóre Entropy podle režimu. Restart, omezené návraty a pevné hranice; prokázaný konflikt svislých sloupců River odlišit od pouhého vyčerpání rozpočtu.

**2.5 Related work and the contribution of this thesis:** syntéza Merrella, Guminova implementace, výzkum Kartha a Smithe a Cooperův Sturgeon-MKIII (2023). Vymezit rozdíl mezi lokálními pravidly a modelem herních mechanik, který může doložit dokončitelnost úrovně. Výzkum algoritmu neodvozovat z kvalifikačních prací.

### 3. Problem and Requirements Analysis

**3.1 Intended use and scope:** kresba nebo šablona, inspekce, generování a vysvětlení výsledku. Čtyřokolí bez modelu pohybu hráče.

**3.2 Functional requirements:** R1–R10, včetně opakovatelnosti a biomů; každý požadavek má pozorovatelné akceptační kritérium.

**3.3 Quality and acceptance criteria:** platnost sousedností, úplnost, zachování starých buněk, reprodukovatelnost, limity prostředků a rozdíl mezi testem algoritmu a UI.

**3.4 Evaluation measures and comparison units:** definice hran, čtyřsouvislých oblastí, zastoupení, největší oblasti, času a alokací. Rozlišit seed, problém, konfiguraci a časové opakování. Vysvětlit shodné Coast/River a zkreslení času při různých množinách úspěšných seedů.

### 4. Application Design

**4.1 Architecture and workspace lifetime:** diagram komponent, DataManager, WFCCore a InfiniteMapGenerator, scoped stav a serializace požadavků.

**4.2 Tiles and state ownership:** identita a vzhled, aktuální editace, zmrazený recept, dokončené bloky, domény a odlišné historie/diagnostika.

**4.3 Chunk boundaries and request order:** bloky 20 × 20, záporné souřadnice, atomické publikování a závislost na trase.

**4.4 Biome constraints:** hrubá mapa, členství, kompatibilita biomů a záměrné vyřazení z hlavní experimentální matice.

**4.5 Reconstructing a saved world:** recept a trasa oproti ukládání hotových buněk, kompatibilita runtime a algoritmu.

**4.6 Design choices and their costs:** důvody a nevýhody serverového režimu, pevných bloků, snímků domén a rekonstrukce projektu. Neprohlašovat neporovnanou alternativu za pomalejší.

### 5. Implementation

**5.1 Constructing the rule model:** stabilní pořadí dlaždic, odvozená a ruční pravidla, mezery a neperiodické okraje, výpočet vah v logaritmech.

**5.2 Propagation and bounded search:** fronta změn, pseudokód jednoho pokusu, explicitní větvení Restart/backtracking, nejvýše 32 snímků a osm pokusů, uniformní volba alternativ po návratu.

**5.3 Editor interaction and diagnostics:** souřadnice, undo, přehrávání hotové historie a omezená stopa posledního pokusu. Nezaměňovat za živé zastavení řešiče.

**5.4 Projects and experiment runners:** validace a dočasná rekonstrukce, limity, tři předvolby na stránce Experiments: Pilot matrix, Backtracking study a Chunk-boundary study. Následné studie používají společnou třídu Studies v aplikaci i konzolovém nástroji a vložený archivovaný plán s původními ID dlaždic. Výchozích třicet seedů odpovídá původnímu protokolu; menší počet slouží k rychlé kontrole. Popsat rozsah času, rozdíl mezi timeoutem běhu a zrušením dávky, úplné CSV a opakování přesných vstupů z JSON balíčku. Integrační opakování potvrdilo původní výsledky, ale nenahrazuje archivovaná měření výkonu.

### 6. Testing (zbývá 9–11 stran)

6.1 Prostředí, přesná identifikace měřeného zdroje, runtime a protokol. Nezaměnit původní necommitovaný strom identifikovaný hashi za vydanou revizi. Oddělit funkční kontroly a měření výkonu.

6.2 Správnost a akceptace R1–R10: název automatické kontroly či ručního scénáře, vstup, očekávaný invariant, skutečný výsledek, verze. Použít stávající záznamy, ale před finálním odevzdáním je ověřit na výsledném snapshotu. Uvést, že konzolové kontroly se spouštějí přes `dotnet run`, nikoli automaticky přes `dotnet test`.

6.3 Pilot a VO2: distribuce oblastí a zastoupení podle vzoru, režimu a výběru buňky. Vyhodnotit všech třicet seedů; nevyvozovat typické chování jen z obrázku River. Stejné nesměrové případy Coast/River nepočítat dvakrát jako různá pravidla.

6.4 Hranice a VO1: 40 × 40 a 60 × 60, tři trasy, kladné i záporné souřadnice. Uvést dokončení a kontroly publikovaných hran i starých buněk. Zobrazit chybějící blok jako neúplný svět, nikoli jako bezchybný hotový výsledek.

6.5 Obnova a VO3: 90 problémů, 810 spuštění, limity 10/100. Uvést 57/90 proti 90/90, čas, alokace a přítomnost skutečných návratů. Čas porovnávat také na společně úspěšných seedech; vysvětlit dodatečný rozpočet práce a náklady snímků na snadném Synthetic31. Z limitu 100 nevyvozovat přínos, který data neukazují.

6.6 Integrace a vysvětlitelnost: jeden konkrétní rozpor a návrat ve stopě, rekonstrukce projektu po další editaci vstupu, izolace relací a chybové stavy. Zahrnout přepnutí předvoleb, zrušení dávky, export CSV/JSON a opakování stažených balíčků. Ověření společného runneru zopakovalo všech 810 běhů obnovy a 1 620 běhů hranic se shodou všech nečasových a nealokačních polí; jde o regresní kontrolu, nikoli další nezávislý experiment. Bez účastníků popsat kontrolu scénářů, nikoli prokázanou výukovou hodnotu.

### 7. Discussion of Results (zbývá 4–5 stran)

Odpovědět odděleně na RQ1–RQ3 s odkazem na konkrétní výsledky. Porovnat závěry s vědeckými zdroji. Vysvětlit vhodnost režimů pro orientované mapy, velké oblasti či pružnější lokální vzory; nepředpokládat univerzálního vítěze. Uvést omezený výběr vzorů, třicet seedů, duplikace, různý rozpočet obnovy a nejistotu desktopových časů.

Rozlišit platnost hran, dokončení mapy, průchodnost hry a použitelnost rozhraní. Navazující práce: globální omezení, přehodnocování hran, odkládání bloků, překrývající se model, živé krokování či uživatelská studie. Již hotové funkce nevydávat za budoucí přínos.

### 8. Conclusion (zbývá 1–2 strany)

Zhodnotit splnění zadání, uvést konkrétní odpovědi a přínos. Závěr nemá jen převyprávět obsah kapitol. Uvést nejdůležitější omezení bez nových nepodložených výsledků.

### Literatura a přílohy

Současný seznam obsahuje 12 skutečně citovaných zdrojů. Příloha A obsahuje číselné shrnutí pilotu, úplné 4 × 4 vzory obnovy, tabulku obnovy a výsledky hranic. Data zůstávají lokální a nezveřejněná. Pro odevzdání doplnit oficiální zadání ze STAG a připravit použitelný archiv zdrojů, přesných vstupů a raw dat; veřejný DOI doplnit pouze po skutečném, později schváleném zveřejnění. Dopsat také jméno, program, vedoucího a konečné datum odevzdání.

## Provedené studie a případné další rozšíření

Závazný popis již provedených studií je v `docs/experiments/extended-study-plan.json` a v dokumentaci experimentů. Zahrnuje dokončený pilot, studii obnovy a studii hranic. Následující širší protokol je možnost pro další práci; matice s rozměrem 80 × 80 ani její počet 4 860 WFC běhů zatím nebyly provedeny a nesmějí být prezentovány jako výsledky.

1. **Archivace:** uložit projekt a exportovat experimentální balíček. Zachovat přesné ID dlaždic, vstupní buňky, pravidla, plán, raw CSV a revizi kódu. Pro opakování používat stejný archiv, nikoli znovu vytvořenou podobnou kresbu.
2. **Vstupy:** Coast, Forest a River; doplňkově ruční vzory se stejnými přípustnými dvojicemi a rozdílnými četnostmi. Pro obnovu použít i obtížný regresní vzor. Izolovaná buňka slouží jako kontrola selhání, ne jako reprezentativní mapa.
3. **Rozměry:** 20 × 20, 40 × 40 a 80 × 80. Pevná trasa požaduje bloky po řádcích od (0, 0). Nejde o srovnání různých velikostí interního bloku; ten zůstává 20 × 20.
4. **Faktory:** tři režimy pravidel × tři strategie výběru buňky × dvě strategie obnovy. Přidat rovnoměrné nezávislé náhodné rozmístění bez omezení jako kontrolu.
5. **Opakování:** alespoň 30 seedů na konfiguraci, `experiment-000000` až `experiment-000029`. Pro výkonnost zopakovat celé dávky a zaznamenat podmínky. Matice tří vzorů a tří velikostí má 4 860 WFC běhů + 270 kontrolních běhů. Počet seedů není počet nezávislých opakování měření téhož seedu.
6. **Podmínky:** Release, bez diagnostické stopy a renderování v měřeném úseku, bez biomů v hlavní matici. Před konfigurací proběhne neměřený WFC běh 20 × 20. Každý měřený běh má čerstvý generátor.
7. **Čas:** zahrnuje vytvoření pravidel a generování celé trasy. Nezahrnuje výpočet metrik, export a UI. Vést zvlášť distribuci úspěšných běhů a informaci o selháních; rychlé selhání není zrychlení generování.
8. **Paměť:** `allocated_bytes` jsou spravované alokace na vlákně řešiče. Není to maximum pracovní sady ani trvale držená paměť. Vedle uvést počet uložených dlaždic. Pro tvrzení o špičkové paměti by bylo nutné zvláštní profilování.
9. **Správnost a struktura:** počet nepřípustných hran, počet čtyřsouvislých oblastí stejného typu, podíl největší oblasti a zastoupení typů. U neúplného výsledku jsou metriky vztaženy jen k uloženým buňkám a musí být označeny jako neúplné.
10. **Kontrolní generátor:** používá `Random(integer seed)` a rovnoměrný výběr; jeho seed je v CSV označen jinak. Sousednost se kontroluje podle nesměrových naučených pravidel. `success=true` u kontroly znamená úplné přiřazení buněk, nikoli splnění omezení. Nevydávat tuto řádku za samostatnou kontrolu zachování směrových pravidel.
11. **Vyhodnocení:** počet dokončení/n, podíl a interval nejistoty, medián, mezikvartilové rozpětí a p95 času; stejné rozdělení pro alokace. Párovat WFC varianty podle vzoru, velikosti a seedu. U podmnožiny společně úspěšných běhů uvést její velikost a možné výběrové zkreslení. Při statistických testech zdůvodnit předpoklady a vícenásobná srovnání.
12. **Výstupy:** tabulka úspěšnosti, graf času podle velikosti, srovnání alokací a obnovy, graf zastoupení dlaždic a několik předem určených vizuálních ukázek. Nevybírat pouze nejhezčí mapy.

Součástí repozitáře je `scripts/summarize-experiments.py`: poskytuje souhrny konfigurací, medián/p95 úspěšných běhů, počty selhání a Wilsonovy intervaly dokončení. Pro finální práci doplnit potřebné grafy a analýzu konkrétních otázek podle skutečných dat. Opakované měření stejného seedu ani časové závislosti nejsou automaticky nezávislé vzorky pro intervaly spolehlivosti.

## Mapování implementace na kapitoly a důkazy

| Část | Odpovědnost / důkaz | Kapitola |
| --- | --- | --- |
| `Algorithm/InfiniteMapGenerator.cs` | Propagace, tři režimy, bloky, biomy, restart/backtracking | 2, 4, 5, 6 |
| `Algorithm/WFCCore.cs`, `WorldPersistence.cs` | Serializace požadavků, zmrazený recept, trasa, publikování | 4–6 |
| `Data/DataManager.cs`, `WorkspaceEditing.cs` | Stav relace, katalog, paleta, editor, oprava referencí | 3–6 |
| `Data/ProjectFiles.cs`, `TileImages.cs` | Validace, ukládání, atomická obnova, dekódování obrázků | 4–6 |
| `Components/Display/RuleInspector.razor`, `SolverInspector.razor` | Vysvětlení pravidel a skutečných diagnostických událostí | 5–6 |
| `Algorithm/Experiments.cs`, `Algorithm/Studies.cs`, stránka Experiments | Pilotní matice a pevné studie obnovy/hranic, nezávislé kontroly, CSV a opakovatelné JSON balíčky | 4–6 |
| `tests/WaveFunctionCollapseWeb.Studies` | Konzolový vstup do stejné třídy Studies a archivovaného protokolu | 5–6 |
| `tests/WaveFunctionCollapseWeb.Checks` | Spustitelný regresní nástroj včetně obnovy a izolace | 6 |
| `tests/map-coordinates.check.cjs`, CI | Ověření převodu souřadnic a opakované spouštění kontrol | 6 |

Příkazy pro spuštění a opakování experimentálního balíčku jsou v README. Kontroly jsou konzolový program; `dotnet test` je sám nespustí. Pro tabulku testů uvést název kontroly, invariant, výsledek a revizi aplikace. Úspěch CI na jiné platformě uvést teprve po skutečném dokončení běhu.

## Doporučené obrázky a přílohy

- Diagram architektury a životního cyklu relace.
- Malý ručně kontrolovatelný příklad propagace včetně rozporu a návratu.
- Stejný vstup v nesměrovém, směrovém a váženém režimu.
- Ukázka pevné hranice bloků a neřešitelného rozšíření.
- Rozlišení přehrávání umístění a diagnostické stopy.
- Uživatelská příručka, testovací protokol a identifikace verze.
- Přesné vstupní projekty a experimentální balíčky; raw CSV, souhrny a zdroje grafů.
- Doklad původu/licencí použitých obrázků a knihoven. Původ dodaných dlaždic ověřit před zveřejněním práce.

## Výchozí odborné zdroje

- GUMIN, Maxim. **WaveFunctionCollapse**. Zdrojový kód a vysvětlení modelů: <https://github.com/mxgmn/WaveFunctionCollapse>. Uvést konkrétní prostudovanou revizi a datum přístupu.
- KARTH, Isaac; SMITH, Adam M. **WaveFunctionCollapse is Constraint Solving in the Wild**. FDG 2017. DOI: [10.1145/3102071.3110566](https://doi.org/10.1145/3102071.3110566). [Autorský text](https://adamsmith.as/papers/wfc_is_constraint_solving_in_the_wild.pdf).
- Oficiální dokumentace ASP.NET Core / Blazor pro režim Interactive Server a životnost scoped služeb; konkrétní kapitoly citovat podle skutečně použitého textu. [Vstup do dokumentace](https://learn.microsoft.com/aspnet/core/blazor/).
- [Oficiální politika podpory .NET](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) pro zdůvodnění cílového runtime.

Doplnit skutečně prostudované odborné zdroje k procedurálnímu generování, konzistenci omezení a metodice experimentů. Bibliografické záznamy upravit podle požadavků školy. Abstrakt, klíčová slova, seznam zkratek a formální části převzít ze školní šablony; výsledky do abstraktu doplnit až po vyhodnocení.
