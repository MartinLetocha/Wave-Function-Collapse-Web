# Osnova bakalářské práce

## Název a stav

**Procedural Generation of Computer Game Maps**

Stav k 26. prosinci 2026. Anglické i české znění obsahuje všech osm kapitol, seznam literatury a přílohu s podklady k experimentům. Hlavní měření proběhla ve verzi 2.1. Shoda vygenerovaných map se ověřila zvlášť u verzí 2.1.1 a 2.1.2.

Po zalomení ve Wordu má **anglická verze 49 stran, z toho 38 stran hlavního textu**, a **česká verze 50 stran, z toho 39 stran hlavního textu**. Obě mají čtyři strany úvodních náležitostí, dvě strany literatury a pět stran přílohy. [Metodika FIM 9/2025](https://www.uhk.cz/file/edee/fakulta-informatiky-a-managementu/uredni-deska/ridici-akty/vynosy-dekana/2025/metodicke-pokyny-pro-vypracovani-bakalarskych-a-diplomovych-praci.pdf) doporučuje 35–45 stran hlavního textu. Po vložení oficiálního zadání a vyplnění titulního listu bude třeba znovu zkontrolovat zalomení.

Cílem práce je implementovat a vyhodnotit varianty WFC pro dvourozměrné herní mapy v C# a Blazoru. V editoru lze upravit vzor, prohlédnout si odvozená pravidla a na stejném seedu porovnat jejich vliv na výsledek. Práce zkoumá i to, co se stane, když už část mapy nelze měnit.

## Výzkumné otázky a odpovědi

| Otázka | Doložený výsledek | Meze interpretace |
| --- | --- | --- |
| RQ1. Dodržuje generátor pravidla sousedství uvnitř bloků i na jejich hranicích a zachová dříve umístěné dlaždice? | Bez porušení u 253 040 dvojic na hranicích a 7 931 360 vnitřních dvojic. Při 13 594 400 porovnáních starších dlaždic se žádná nezměnila. | Dokončeno bylo 1 560 z 1 620 světů. Ve všech 94 mezerách vylučovaly pevné okolní dlaždice platné doplnění. Chybějící hrany hodnocení nezahrnuje. |
| RQ2. Jak se u stejných vzorů a seedů mění podíly dlaždic a propojené oblasti podle režimu pravidel? | U vzoru River se strategií Entropy a restartem spojovala voda horní a dolní okraj v 0 ze 30 nesměrových, ve 30 ze 30 směrových a v 8 ze 30 vážených map. Vážený režim měl průměrně 22,45 % vody a medián 0 %. | Se strategií Entropy měla každá směrová mapa dvě až šest koryt. Ve všech osmi propojených vážených mapách sahala voda i k oběma bočním okrajům. Souvislost vody sama o sobě neurčuje hratelnost. |
| RQ3. Jak omezené zpětné prohledávání ovlivňuje dokončení, čas a objem alokované paměti oproti restartu? | Restart dokončil 56 z 90 úloh. Oba limity zpětného prohledávání dokončily všech 90. U vzoru Synthetic31 stálo ukládání stavů čas i paměť, přestože k návratu nedošlo. | Metody měly odlišné možnosti prohledávání. Tabulka 7 páruje společné úspěchy, tabulka 1.2 v příloze zahrnuje i cenu neúspěšných pokusů. |

Kontroly požadavků R1–R10 zahrnují editor, uložení projektu, verzování, diagnostiku, biomy a exporty. Uživatelská studie neproběhla. Přínos pro výuku zůstává otevřenou otázkou.

## Struktura dokončeného textu

### 1. Introduction

Příklad řeky a mostu ukazuje rozdíl mezi sousedstvím dvou dlaždic a vlastností celé mapy. Oddíl **1.1 Aims and method** vymezuje cíl a tři výzkumné otázky, vysvětluje výběr literatury a shrnuje použití nástrojů AI a automatických kontrol. Oddíl 5.5 popisuje vlastní práci a využití AI při vývoji. Přehled pomoci s rukopisem a softwarem je za prohlášením o samostatném vypracování práce.

### 2. Theoretical Background

- **2.1 Tile models and constraint propagation** — proměnné, domény, oboustranná přípustnost kontaktu, dlaždicový a překrývající se model, lokální konzistence versus úplné řešení.
- **2.2 Rule representations** — jednotná terminologie undirected, directional a weighted. Mapování na UI „Tile by tile“, „Directional“ a „Weight“. Všechny tři režimy pracují s dlaždicemi. River slouží k vysvětlení extrakce pravidel. Naměřené výstupy patří do kapitoly 6.
- **2.3 Weights and clustering** — podmíněné četnosti, součin vah při více pevných sousedech, normalizace a zpětné posilování vody i trávy. Vysázený vzorec a vypočtený příklad rozlišují lokální pravděpodobnost od celkového podílu terénu.
- **2.4 Cell selection and recovery** — právě tři strategie Entropy, Random a Sequential. Entropy používá počet možností v nevážených režimech a Shannonovu entropii v režimu váženém. Obnova je samostatná volba.
- **2.5 Related work and the contribution of this thesis** — vědecké práce o WFC, model synthesis, hierarchii, škálování a ověřitelné hratelnosti. Článek Infinite Modifying in Blocks doplňuje pohled z praxe.

### 3. Problem and Requirements Analysis

- **3.1 Intended use and scope** — editor a demonstrátor, čtyřokolí, absence herního modelu a záruky globální průchodnosti.
- **3.2 Functional requirements** — R1–R10 pro editaci, pravidla, režimy, bloky, vysvětlení, obnovu, projekty, experimenty, reprodukci a biomy.
- **3.3 Quality and acceptance criteria** — lokální platnost, úplnost, neměnnost publikovaných buněk, reprodukce, bezpečné odmítnutí poškozených projektů a omezení prostředků.
- **3.4 Evaluation measures and comparison units** — podíly, čtyřsouvislé oblasti stejného typu, největší oblast, párové rozdíly, společné úspěchy, medián opakování před mediánem přes seedy, přesné hranice měření.

### 4. Application Design

- **4.1 Architecture and workspace lifetime** — Blazor Interactive Server, scoped DataManager, koordinátor WFCCore a oddělený solver.
- **4.2 Tiles and state ownership** — identita a zobrazení dlaždice, aktuální editace, zmrazený WorldRecipe, domény, hotové buňky, historie a stopa.
- **4.3 Chunk boundaries and request order** — bloky 20 × 20, záporné souřadnice, atomické publikování, pevné hranice a význam trasy.
- **4.4 Biome constraints** — hrubá mapa biomů, omezení členství a podpory kontaktů. Funkční ověření, ale žádný měřený přínos v hlavních maticích.
- **4.5 Reconstructing a saved world** — Uložený projekt obsahuje předpis generování, pořadí požadavků, aktuální úpravy i přesnou pozici přehrávání. Načítání nejdřív sestaví a ověří nový stav. Při shodné hlavní verzi .NET lze načíst projekty verzí 2.1, 2.1.1 a 2.1.2.
- **4.6 Design choices and their costs** — serverové provedení, neměnné bloky, snímky domén při backtrackingu a cena rekonstrukce.

### 5. Implementation

- **5.1 Constructing the rule model** — stabilní pořadí, četnosti, směrové množiny, ruční pravidla a logaritmický výpočet vah. Oba výpisy C# pocházejí z verze 2.1.1. První ukazuje výpočet podmíněných vah.
- **5.2 Propagation and bounded search** — Propagace omezení, nejvýše 32 uložených rozhodnutí, omezený počet návratů a až osm pokusů. Rozpor před první volbou ukončí výpočet daného bloku. Výpis 2 ukazuje zúžení domény. Ve verzi 2.1.2 lze nezměněné domény sdílet mezi snímky. Algoritmus 1 popisuje celý postup. Odvození seedu vychází z jednoznačně zakódovaných vstupů a SHA-256.
- **5.3 Editor interaction and diagnostics** — Vrácení tahu v šabloně zachová původní ruční kresbu. Přehrávání umístění a záznam rozhodování řešiče mají odlišný účel. Poloha 50 na posuvníku odpovídá 197 ze 400 umístění. Časované přehrávání lze uložit i přesně po 200 umístěních. Jeden návrat obnoví celou mřížku v jediné události. Obrázky 3–6 ukazují skutečné rozhraní aplikace.
- **5.4 Projects and experiment runners** — validace projektu, tři předvolby, společný kód pro web a příkazový řádek, CSV/JSON, zachování neúspěchů a zrušení celé dávky. Exportní plán umožňuje znovu provést zaznamenaná měření.
- **5.5 My contribution and the use of AI** — Autor navrhl architekturu a vytvořil první funkční generátor WFCCore (revize `15819a6`). Oddíl rozlišuje práci na prototypu, zadávání dalších úprav a pomoc nástrojů Codex a ChatGPT. Uvádí náklad 100 USD, příklad revize metody `CaptureRecipe` a test s trávou a vodou. Automatické kontroly doplňuje samostatný přepočet sousedství v Pythonu.

### 6. Testing

- **6.1 Evaluation setup** — Původní měření v Linuxu s .NET 10.0.14 používá verzi 2.1. Tři hlavní experimenty zahrnují 4 050 spuštění WFC. Zvlášť se počítá 90 náhodných kontrol a 1 080 dodatečných běhů na trasách kolem počátku.
- **6.2 Functional verification** — V sestavení Release prošlo všech 44 kontrol archivované verze 2.1.1 a všech 54 kontrol verze 2.1.2. U obou prošel i test souřadnic v JavaScriptu. Tabulka 3 přiřazuje výsledky k požadavkům R1–R10. Test v prohlížeči ověřil všech 24 kliknutí, vrácení tahu v šabloně, načtení projektu, popis volby buňky i zrušení běhu. Při jednom seedu obsahovaly exporty CSV i JSON 27 řádků u zpětného prohledávání a 54 u hranic bloků.
- **6.3 Rule modes and output structure** — Celkem 1 620 běhů WFC dalo 690 různých mřížek. Srovnání režimů vychází z 810 map s restartem. Nesměrová pravidla pro Coast a River se shodují. U náhodné kontroly připadlo na každý z těchto vzorů 5 096 porušení z 22 800 hran. Forest povoluje všech devět dvojic. Tabulka 5 porovnává spojitost vody u vzoru River.
- **6.4 Backtracking and its cost** — Každá kombinace vzoru, seedu a způsobu obnovy se opakovala třikrát. Tabulka 7 srovnává čas a alokace na stejných vyřešených úlohách. U vzoru Synthetic97 je taková úloha jen jedna. Proto tabulka 1.2 uvádí i mediány přes všech třicet seedů každého vzoru.
- **6.5 Chunk boundaries and request order** — V 60 neúplných světech chybělo 94 bloků. Nezávislá kontrola u každého našla buňku bez přípustné dlaždice. Tabulka 9 ukazuje osm konfliktních sloupců vzoru River pro seed experiment-000000. Ve všech třiceti chybějících středových blocích vzoru River si horní a dolní okraj odporovaly celkem ve 405 ze 600 sloupců. Dodatečné průchody stejnými souřadnicemi oddělují vliv pořadí od polohy.
- **6.6 Reproducibility checks** — Všech 5 130 uložených hashů výstupů WFC se shodovalo s výsledky obou verzí 2.1.1 a 2.1.2. Počet pokusů u 94 neřešitelných požadavků klesl ze 752 na 94. Samostatné kontroly přepočítaly metriky a 1 231 200 hran pilotních map a porovnaly 1,6 milionu dvojic pseudonáhodných posloupností.

### 7. Discussion of Results

- **7.1 Answers to the research questions** — přímé odpovědi na RQ1–RQ3 v rozsahu skutečně získaných důkazů.
- **7.2 Relation to existing approaches** — interpretace pomocí constraint solving, rozdíl oproti překrývajícím se úpravám, připraveným sadám Nested WFC, hierarchii a modelům s ověřeným průchodem.
- **7.3 Suitability for game maps** — Pro úroveň s jedním mostem se zkoumá požadavek na právě jedno koryto od severu k jihu, které se nedotýká bočních okrajů. Nevyhověla žádná z 90 map v tabulce 5. Po zahrnutí všech strategií výběru buňky vyhověly dvě z 270 map vzoru River vytvořených s restartem. Průchodnost závisí na pravidlech pohybu hráče.
- **7.4 Limitations and further work** — Omezený počet vzorů, opakování výstupů, rozdílné rozpočty a jediné měřicí prostředí. Analýza okrajů a řeky vznikla dodatečně. Další práce může prověřit vratné změny domén, slučitelnost hranic, dostupnost cíle, živé krokování a uživatelskou studii.

### 8. Conclusion

Na příkladu řeky se ukazuje rozdíl mezi platným sousedstvím a tvarem mapy, který hra potřebuje. Zpětné prohledávání pomohlo tam, kde ještě šlo změnit předchozí volbu. U pevných hranic rozhodovalo i pořadí, v jakém si hráč vyžádá další části mapy.

### Seznam literatury a příloha 1

Seznam literatury zahrnuje 15 očíslovaných zdrojů. Teoretické kapitoly vycházejí především z odborných článků a knihy o procedurálním generování obsahu. Čísla citací jsou viditelný text s interním odkazem na příslušný záznam, takže jejich zobrazení nezávisí na poli poznámky. Záznam Karth & Smith 2022 obsahuje DOI 10.1109/TG.2021.3076368. Vlastní datový balíček a lokální commit nejsou položkami bibliografie.

Příloha 1 má v záhlaví označení vpravo nahoře. Její stránky jsou bez čísel. V obsahu lze přejít na přílohu a na všechny tři oddíly pomocí vnitřních odkazů. Oddíl **1.1 Experimental inputs and data availability** uvádí úplné vstupy, název archivu a jeho kontrolní součet SHA-256. Oddíl **1.2 Recovery costs and centered routes** obsahuje náklady na úlohu a srovnání tras. Oddíl **1.3 Structural summaries** uvádí výsledky podle vzoru a režimu. Tabulka 1.5 vysvětluje shodné řádky pro nesměrový Forest. Všech devět kontaktů je povoleno, takže strategie Entropy a Random provedou při stejném seedu shodné volby. Tabulka 1.7 uvádí počty map po postupném uplatnění podmínek pro umístění mostu.

Práce obsahuje osm obrázků včetně čtyř snímků aplikace a dva výpisy C#. Obrázek 7 porovnává mapy River a obrázek 8 rozdělení podílu vody. Průměrný podíl vody u směrového vzoru Coast se strategií Sequential činí 91,025 %. Tabulka 1.4 jej uvádí zaokrouhlený na 91,0 %. Počty oblastí a podíl největší oblasti shrnuje mediánem. Anglický text používá americký pravopis.

## Evidence a opakovatelnost

[Lokální elektronická příloha](experiments/WFC-thesis-reproducibility-2.1-reviewed.zip) obsahuje původní archiv s měřeními, zdrojové soubory měřené verze, aplikaci 2.1.1 a ověřovací skripty. V repozitáři lze příkazem `python scripts/check-thesis-replay.py` přepočítat výsledky pro vzor River v tabulkách 9 a 1.7. [Popis verzí a příkazy](experiments/algorithm-2.1.md) doplňuje [ověřovací záznam](verification.md). Archiv nebyl zveřejněn a nemá DOI.

### Počty použitých měření

- **Pilot** zahrnuje 1 620 spuštění WFC a 90 náhodných kontrol. V žádném běhu WFC nedošlo k porušení pravidel ani k návratu. Pro RQ2 se porovnává 810 map vytvořených s restartem ve 27 skupinách po třiceti.
- **Obnova** zahrnuje 810 měření pro 90 úloh. Restart vyřešil 56 úloh, oba limity zpětného prohledávání po 90. Oproti restartu se podařilo vyřešit o pět úloh více u vzoru Regression4x4 a o 29 u vzoru Synthetic97. U vzoru Synthetic31 uspěly všechny tři metody.
- **Hranice bloků** se ověřovaly na 1 620 světech, z nichž 1 560 bylo úplných. Všech 94 chybějících bloků připadlo na směrové vzory Coast a River o velikosti 60 × 60 s požadavkem na počáteční blok až na konci trasy.
- **Dodatečné průchody kolem počátku** přidaly 1 080 úplných světů. Ke srovnání se použilo 540 původních průchodů v pořadí origin-last, z nichž 480 bylo úplných. Při velikosti 40 × 40 jsou tyto trasy totožné s průchodem po řádcích kolem počátku.
- **Vážený režim u vzoru River se strategií Entropy** vytvořil 18 map bez vody. Ve třech mapách voda zabírala 0,25 %, 0,5 % a 8,5 % plochy. Ve zbývajících devíti tvořila 67,75–87 %. Průměr přes všech 30 map činil 22,45 % a medián 0 %.

Reprodukce vyžaduje vzor nebo pravidla, identifikátory a pořadí dlaždic, seed, parametry, verzi algoritmu, běhové prostředí a trasu požadavků. Pro měření času je rozhodující původní sestavení.

## Zbývající údaje autora před odevzdáním

- Doplnit jméno, program a vedoucího s akademickými tituly. Tyto údaje zatím zůstávají prázdné.
- Připojit skutečné zadání z IS STAG, které nebylo dodáno. Nenahrazovat je přepisem zadání ze zprávy.
- Osobně zkontrolovat text, zdroje, kód, výsledky a prohlášení o použití AI. Následně vyplnit datum a podpis podle požadavků školy.
- Při předání reprodukčních souborů přiložit lokální ZIP a skript `scripts/check-thesis-replay.py` pro tabulky 9 a 1.7. Souhrnné výsledky v dokumentu jsou samostatně čitelné. Trvalý veřejný odkaz lze přidat až po skutečném publikování schváleném autorem.
