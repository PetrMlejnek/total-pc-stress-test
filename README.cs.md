# Total PC Stress Test

Malý nástroj pro Windows, který zatíží procesor a paměť stolního počítače nebo notebooku a srozumitelně řekne, jestli počítač zůstal stabilní.

[English](README.md) · **Česky**

![Total PC Stress Test během společného testu procesoru a paměti](docs/screenshot-stress-test.png)

*Snímek je z anglického rozhraní, program umí i češtinu a dalších dvanáct jazyků. Jde o krátkou ukázku, která zatěžuje 3 z 12 vláken procesoru a 1 GB paměti. Ve výchozím nastavení test zatíží všechna vlákna a téměř všechnu volnou paměť.*

Hodí se po osazení nové nebo použité paměti či procesoru, po zapnutí XMP/EXPO nebo přetaktování a tehdy, když počítač bez zjevné příčiny zamrzá nebo se restartuje. Je to jeden malý program, nic se neinstaluje a nepotřebuje oprávnění správce. Rozhraní je ve 14 jazycích, viz [Jazyk](#jazyk).

> **Než test spustíte, uložte si rozdělanou práci.** Nestabilní počítač může během testu zamrznout nebo se restartovat a neuložená práce v ostatních programech by se ztratila. Test také procesor silně zahřeje, proto se ujistěte, že funguje chlazení. Program nemá tepelnou pojistku: test při přehřátí sám nezastaví a na mnoha počítačích teplotu ani nedokáže přečíst. Ochrana před přehřátím zůstává na procesoru a BIOSu, které procesor zpomalí nebo počítač vypnou.

## Co dělá

- **Test procesoru**: každé vlákno procesoru pořád dokola počítá úlohy, jejichž správný výsledek je předem známý, a každý výsledek se kontroluje. Každé vlákno testu je připoutané ke svému logickému procesoru, takže se špatný výpočet hlásí u konkrétního jádra. Zátěž spojuje výpočty AVX v plovoucí čárce, celočíselné výpočty a skalární plovoucí čárku na malých datech, které nejvíc hřejí, s prací na velkých blocích dat, která prověří procesor, řadič paměti a RAM dohromady. Chyba ve velkých datech se hlásí zvlášť, protože ji může způsobit jádro, řadič paměti i sama paměť RAM.
- **Test paměti**: zabere volnou paměť, požádá Windows o její zamknutí, aby ji neodkládala na disk, a na několika vláknech do ní pořád dokola zapisuje vzory a čte je zpět: náhodná data, samé nuly a samé jedničky, šachovnici, kráčející bit a adresu jako data. Jeden průchod je 27 přejezdů paměti. U každé chyby ohlásí adresu, zapsanou hodnotu a přečtenou hodnotu. Když Windows část paměti zamknout nedovolí, protokol i výsledek uvedou, že byl test paměti slabší.
- **Tři režimy**: procesor i paměť zároveň, jen procesor, nebo jen paměť. Vyberete jeden, zvolíte dobu (10 minut až 8 hodin, nebo do zastavení) a stisknete **Spustit test**. **Zastavit** test předčasně ukončí.
- **Lehká zátěž**, jedna z voleb zátěže procesoru: vlákna procesoru počítají jedno po druhém a mezi nimi jsou pauzy, kdy nepočítá nic. Počítač, který je nestabilní jen při lehké, měnící se zátěži, typicky po snížení napětí procesoru, plnou zátěží často projde a chybu ukáže až tady. Kontrolují se stejné výpočty a chyby se hlásí stejně. Tato zátěž procesor nezahřeje a plnou zátěž nenahrazuje; běží bez testu paměti.
- **Grafy** jako ve Správci úloh: celkové vytížení procesoru, vytížení každého vlákna procesoru a obsazení paměti, vždy s procenty. Frekvence procesoru je vidět jako číslo a jako druhá čára v grafu procesoru. Když Windows frekvenci na okamžik nesdělí, zůstane asi 5 sekund poslední změřená hodnota.
- **Hardwarové chyby, které během testu zaznamenají Windows** (události WHEA-Logger), se počítají a zapisují do protokolu i s poznámkou, kdo je hlásí, pokud to z čísla události plyne: procesor, paměť, nebo sběrnice PCI Express. Záznamy, které jsou jen informační, se nepočítají.
- **Poznámky o teple a škrcení.** Během testu program sleduje, co Windows řeknou bez ovladače: limit výkonu procesoru (čítač „% Performance Limit“; starší Windows, například Windows 7, ho mít nemusí), záznamy Windows o tom, že firmware počítače omezuje rychlost procesoru (Kernel-Processor-Power, událost 37), a tepelnou zónu, která hlásí 90 °C nebo víc. Nic z toho není chyba a verdikt to nemění. Je to poznámka k výsledku: zátěž byla menší, než má být, nebo je potřeba zkontrolovat chlazení. Kde Windows údaj neposkytují, poznámka se vynechá.
- **Protokol se ukládá na disk řádek po řádku.** Chyba se na disk zapíše ve chvíli, kdy ji test najde, takže zůstane zachována, i když počítač hned potom zamrzne. Když počítač uprostřed testu zamrzne nebo se restartuje, program při dalším spuštění oznámí, že minulý test neskončil, a kdy se přerušil.
- **Teplota**, ale jen když ji Windows poskytují bez ovladače (tepelná zóna ACPI). Hodně počítačů ji neposkytuje, zvlášť stolních, a program to pak napíše.

## Stolní počítače i notebooky

Nástroj funguje na obojím. Na notebooku:

- **Připojte nabíječku.** Na baterii procesor nejede naplno, takže test je mírnější, a baterie se rychle vybije. Program na běh z baterie upozorní, zopakuje to v okně před spuštěním testu, zapíše do protokolu a zmíní ve výsledku.
- **Spánek.** Program během testu žádá Windows, aby počítač sama neuspávala. Když počítač přesto usne, například po zavření víka, doba spánku se do času testu nepočítá a protokol i výsledek to uvedou.
- **Pokles frekvence je běžný.** Notebook při plné zátěži obvykle sníží frekvenci procesoru, aby udržel teplotu a příkon v mezích. Není to chyba, ale zátěž je pak menší. Program pokles ukáže nad grafem procesoru, na dlaždici procesoru a jako oranžovou čáru v grafu, zapíše ho do protokolu a zmíní ve výsledku.
- **Malé obrazovky.** V nízkém okně, například na obrazovce 1366×768 nebo při zvětšeném zobrazení, se oba velké grafy zmenší nebo skryjí, aby se vešly grafy jednotlivých vláken.
- Položte notebook na pevnou podložku, aby měl volné větrací otvory.

## Stažení a spuštění

1. Ze stránky [Releases](https://github.com/PetrMlejnek/total-pc-stress-test/releases) stáhněte soubor pro své Windows: `TotalPcStressTest.exe` pro Windows 10 a 11, `TotalPcStressTest-Win7.exe` pro Windows 7.
2. Spusťte ho. Oprávnění správce není potřeba.
3. Zvolte, co testovat a jak dlouho, a stiskněte **Spustit test**.

Soubory nejsou digitálně podepsané. Windows proto mohou při spuštění staženého souboru ukázat varování filtru Microsoft Defender SmartScreen, že jde o nerozpoznanou aplikaci; program pak spustíte volbami **Další informace** a **Přesto spustit**. Smart App Control (Inteligentní řízení aplikací) ve Windows 11 může tam, kde je zapnuté, nepodepsaný program zablokovat úplně a varovat může i antivirový program. Pokud stažený soubor spouštět nechcete, sestavte si program ze zdrojového kódu, viz [Sestavení ze zdrojového kódu](#sestavení-ze-zdrojového-kódu).

Požadavky: Windows 7 nebo novější, 64bitové i 32bitové. Se správným souborem se nic neinstaluje: každý soubor používá .NET Framework, který jeho Windows už mají. Soubory jsou dva a každý slouží 64bitovým i 32bitovým Windows:

- `TotalPcStressTest.exe` pro Windows 10 a 11. Používá .NET Framework 4.x.
- `TotalPcStressTest-Win7.exe` pro Windows 7. Je to tentýž program sestavený pro .NET Framework 3.5, který mají Windows 7 v sobě, takže má běžet i na čerstvě nainstalovaných Windows 7 bez aktualizací a bez připojení k internetu.

`TotalPcStressTest.exe` by měl běžet i na Windows 7, ale až po instalaci .NET Frameworku 4.8. Soubor pro Windows 7 zase běží na Windows 10 a 11 jen tam, kde je zapnutá volitelná funkce Windows „.NET Framework 3.5“; jinde Windows nabídnou její instalaci. Soubor pro Windows 7 běžel na jednom skutečném počítači s 32bitovými Windows 7. `TotalPcStressTest.exe` zatím na Windows 7 ani na 32bitových Windows vyzkoušen nebyl; viz [Stav projektu](#stav-projektu).

Na procesoru bez AVX program část zátěže s AVX vynechá a napíše to.

### Na 32bitových Windows a na Windows 7

Na 32bitových Windows běží program jako 32bitový. Dělá stejné testy a kontroluje stejné výsledky, s těmito omezeními:

- **Najednou otestuje nejvýš asi 1 GB paměti**, ať je jí v počítači kolik chce. 32bitový program má pro sebe i pro testovanou paměť jen 2 GB adres. Program si změří, kolik se vejde, víc nenabídne a pod nastavením paměti to napíše. Na vývojovém počítači vyšel strop mezi 1,0 a 1,2 GB.
- **Zátěž je lehčí.** Výpočty s 64bitovými čísly dělá 32bitový program po několika krocích. Při zkouškách přenesl test paměti za sekundu třetinu až polovinu toho, co 64bitový program, a část testu procesoru s velkými daty zhruba šestinu až čtvrtinu. Část s AVX pracuje s 8 registry najednou místo 16.
- Nalezená chyba je stejně spolehlivá jako na 64bitových Windows: očekávané výsledky jsou tytéž a vyšly na bit stejně.

Windows 7 programu nabízejí méně než novější Windows:

- **Bez teploty.** Windows 7 nemají čítač tepelných zón, takže dlaždice Teplota píše, že ji Windows neposkytují.
- **Frekvence bez turba.** Windows 7 sdělí jen to, na kolik procent své nejvyšší frekvence procesor běží, takže program ukáže nejvýš jmenovitou frekvenci. Pokles frekvence je vidět i tak. Na některých počítačích Windows nesdělí ani to: na jediném dosud vyzkoušeném počítači s Windows 7 (Pentium D) ukazovala verze 1.0.0 frekvenci jako neznámou. Od verze 1.0.1 si program v takovém případě vezme frekvenci z informací Windows o napájení a zapíše to do protokolu; změny frekvence v tomto údaji nemusí být vidět. Na tom Pentiu D takto verze 1.0.1 ukázala 3,38 GHz.

Na spodním řádku okna je vidět verze programu a autor. Odkaz **Aktualizace ke stažení** tam otevře v prohlížeči stránku Releases. Aktualizaci provedete tak, že stáhnete novější soubor a starý jím nahradíte; nastavení i protokoly zůstanou. Program sám se k internetu nikdy nepřipojuje: nekontroluje aktualizace a nic nikam neposílá. Verze je také uvedena na začátku každé uložené zprávy a každého protokolu.

## Jak počítač otestovat

1. Uložte si práci a zavřete ostatní programy.
2. Nechte zvoleno **Procesor i paměť**. Pro první pohled zvolte 10 minut. Než začnete věřit nové paměti nebo novému nastavení v BIOSu, zvolte hodinu nebo víc.
3. Stiskněte **Spustit test** a potvrďte upozornění.
4. Sledujte dlaždice **Výsledek** a **Nalezené chyby**. Test běží s nižší prioritou, aby se počítač dal dál používat, ale počítejte s tím, že bude reagovat pomalu.
5. Až test skončí, přečtěte si verdikt pod ukazatelem průběhu. **Uložit zprávu…** na záložce **Protokol** zapíše textovou zprávu s údaji o počítači, výsledkem a protokolem.

Nastavení na záložce **Test**:

| Nastavení | Co dělá |
|---|---|
| **Zátěž procesoru** | *Střídavě* (doporučeno) střídá 20 sekund největšího zahřátí a 10 sekund velkých dat. Další dvě volby pouštějí jen jedno z toho. *Lehká zátěž* nechá počítat vždy jen jedno vlákno, s pauzami: práce 0,15 až 3 sekundy, pak pauza 0,1 až 0,75 sekundy, pak další vlákno. Její volba přepne test na **Jen procesor**. |
| **Zatížit vláken** | Ve výchozím stavu všechna. Menší počet zatíží nejdřív po jednom vlákně na každém jádře. |
| **Zastavit při první chybě** | Ve výchozím stavu vypnuto. Když je zapnuto, test skončí hned, jak najde první chybu procesoru nebo paměti, a výsledek to uvede. Hodí se při ladění nastavení. |
| **Testovat paměti** | Ve výchozím stavu všechna volná paměť bez rezervy a program ukáže, kolik procent instalované paměti to je. Můžete zadat jiné množství. **Maximum** vrátí výchozí hodnotu. |

Rezerva se nechává volná, aby měly Windows a ostatní programy během testu z čeho brát; záruka, že budou reagovat, to není. Je to 5 % paměti, nejméně 1 GB a nejvíce 4 GB (512 MB u počítačů se 4 GB paměti nebo méně). Na počítači s 1 nebo 2 GB paměti proto zbude k testu jen malá část.

Kvůli rezervě zůstává graf paměti i dlaždice **Paměť RAM obsazena** během testu pod 100 %. Ukazují, kolik paměti je obsazeno v celém počítači, ne jak moc test pracuje: testovaná část se zapisuje a ověřuje celá, stále dokola.

## Jak číst výsledek

| Výsledek | Co znamená |
|---|---|
| **Chyby** | Nalezená chyba je spolehlivý nález: bezchybný počítač tyto výpočty a zápisy do paměti zvládne vždy. Počítač není stabilní. Vypněte v BIOSu XMP/EXPO a přetaktování, zkontrolujte chlazení a usazení modulů a paměťové moduly otestujte po jednom. Chybu ve velkých datech testu procesoru může způsobit procesor, řadič paměti i paměť RAM. |
| **Bez chyb** | Verdikt zní „V tomto testu nebyly nalezeny chyby“ a řádek pod ním uvádí rozsah, jaký test opravdu měl: jak dlouho běžel, kolik vláken procesoru zatížil a jakou zátěží a kolik paměti prověřil. V tomto rozsahu počítač pracoval správně. Zvyšuje to jistotu, ale stabilitu to nedokazuje, a test kratší než asi hodinu ve výsledku sám říká, že je na důkaz příliš krátký. Výsledek také vyjmenuje, co test nepokryl: paměť, kterou používají Windows, nezatížená vlákna, část, která se netestovala vůbec. Čím déle test běží, tím víc vypovídá. Výsledek také uvede, když byl test slabší, než má být: na baterii, při snížené frekvenci procesoru, s pamětí, kterou se nepodařilo zamknout, nebo když počítač během testu spal. |
| **Pozor** | Výpočty vyšly správně, ale Windows během testu zaznamenala hardwarové chyby (WHEA). Hardware je zachytil sám a zpravidla i opravil. Hlásit je může procesor nebo paměť, ale také sběrnice PCI Express či zařízení na ní; protokol to u každého záznamu uvádí. Chyby procesoru nebo paměti jsou známka, že počítač pracuje na hraně. |
| **Zastaveno** | Test byl zastaven dřív, než uplynula jeho doba, a do té chvíle chybu nenašel. Vypovídá méně než test, který doběhl. |
| **Selhal** | Test paměti se nepodařilo spustit, protože Windows nepřidělila paměť, nebo selhal sám program. Nejspíš to není závada počítače, i když program může selhat i kvůli nestabilnímu počítači. |

Protokol uvádí každou chybu. U procesoru vlákno a jádro, očekávanou hodnotu a hodnotu, která vyšla. U paměti adresu, zapsanou hodnotu, přečtenou hodnotu a bity, které se liší. Podrobně se vypíše prvních 50 chyb procesoru na každém vlákně a prvních 200 chyb paměti, další se jen počítají.

Když počítač během testu zamrzne, restartuje se nebo ukáže modrou obrazovku, je to také výsledek: stabilní není. Program při dalším spuštění oznámí, že minulý test neskončil, kdy začal, kdy naposledy dal známku běhu a co si o tom zapsala Windows (neočekávané vypnutí, modrá obrazovka). Upozornění je červené a píše, že počítač není stabilní, jen když si Windows zapsala neočekávané vypnutí nebo pád systému. Samotný nový start Windows to neukazuje: program mohl být ukončen a počítač potom řádně vypnut.

![Okno po testu, který našel chyby](docs/screenshot-errors.png)

*Chyby na tomto snímku byly vloženy záměrně vývojovým přepínačem, aby bylo vidět, jak se hlásí.*

## Co test pod Windows nemůže dokázat

- **Paměť, kterou právě používají Windows a spuštěné programy, otestovat nejde.** Program prověří jen volnou část a ukáže, kolik procent instalované paměti to je. Pro konečný verdikt o paměťovém modulu použijte tester, který se spouští z USB mimo Windows, například MemTest86 nebo Memtest86+. Ten vidí paměť celou.
- **Na 32bitových Windows se najednou otestuje nejvýš asi 1 GB**, viz [Na 32bitových Windows a na Windows 7](#na-32bitových-windows-a-na-windows-7).
- **Test bez chyb není důkaz.** Některé závady se projeví až po hodinách, při určité teplotě nebo při zátěži, kterou žádný test nenapodobí.
- **Adresa chyby paměti je adresa uvnitř programu.** Na kterém modulu chyba leží, Windows bez ovladače neprozradí. Testujte moduly po jednom.
- **Teploty jader nejsou programu bez ovladače dostupné.** Sledujte je programem od výrobce základní desky, notebooku nebo procesoru.
- **Zátěž používá AVX, ale ne AVX2, FMA ani AVX-512.** S těmito instrukcemi může procesor odebírat víc a hřát víc než při tomto testu.
- Grafická karta, disky a zdroj při grafické zátěži se netestují.

## Jazyk

Přepínač jazyka je vpravo nahoře. Program je v češtině, angličtině, němčině, španělštině, francouzštině, italštině, nizozemštině, polštině, brazilské portugalštině, ruštině, slovenštině, ukrajinštině, zjednodušené čínštině a japonštině. Při prvním spuštění se řídí jazykem Windows; když pro něj překlad nemá, použije angličtinu. Volba se ukládá do `%LOCALAPPDATA%\TotalPcStressTest\settings.ini`.

Češtinu a angličtinu psal autor. Ostatní jazyky jsou strojové překlady, které zatím žádný rodilý mluvčí nekontroloval, opravy jsou proto vítané: viz [CONTRIBUTING.md](CONTRIBUTING.md#translations). Text, který v překladu chybí, se ukáže anglicky.

Protokol i uložená zpráva jsou v jazyce, na který je program přepnutý.

## Světlý a tmavý vzhled

Tlačítkem s napůl vyplněným kolečkem vpravo nahoře, vedle přepínače jazyka, přepnete mezi světlým a tmavým oknem. V jeho nabídce jsou volby **Podle systému**, **Světlý** a **Tmavý**. Dokud si nevyberete, řídí se program nastavením Windows (Windows 10 a 11; starší systémy začínají světle). Volba se ukládá do téhož souboru `settings.ini`. Během testu vzhled změnit nejde.

Tmavé záhlaví okna a tmavé posuvníky potřebují Windows 10 verze 1809 nebo novější; ve starších Windows zůstávají tyto dvě části světlé, protože tam jejich tmavá podoba není. Všechno ostatní v okně je tmavé i tam.

## Soubory, které program zapisuje

Všechno je ve složce `%LOCALAPPDATA%\TotalPcStressTest`:

| Soubor | Obsah |
|---|---|
| `settings.ini` | Zvolený jazyk a vzhled |
| `logs\` | Jeden protokol pro každý test, pojmenovaný podle data a času spuštění |
| `running.state` | Existuje jen po dobu testu. Podle něj program při dalším spuštění pozná test, který neskončil. |

## Příkazová řádka

| Parametr | Co dělá |
|---|---|
| `--lang <kód>` | Použije pro toto spuštění daný jazyk, například `--lang de`. |
| `--theme light`, `--theme dark` | Použije pro toto spuštění daný vzhled. |

Další parametry slouží k vývoji a zkoušení. Jsou popsány v [CONTRIBUTING.md](CONTRIBUTING.md) (anglicky).

## Sestavení ze zdrojového kódu

Nejsou potřeba žádné vývojové nástroje. Sestavení používá kompilátor C#, který je součástí Windows.

```
build.cmd
```

Vedle skriptu vznikne `TotalPcStressTest.exe`, a pokud má počítač soubory .NET Frameworku 3.5 (funkce Windows „.NET Framework 3.5“), také `TotalPcStressTest-Win7.exe`; bez nich se druhý soubor přeskočí.

## Stav projektu

Verze 1.0.0 byla první vydání; verze 1.0.1 přidává druhý zdroj frekvence procesoru pro počítače, kde ji Windows obvyklou cestou nesdělí, a přes krátký výpadek podrží poslední změřenou frekvenci. Téměř všechno se ověřovalo na jednom stolním počítači (AMD Ryzen 5 5600X, 32 GB DDR4, 64bitové Windows 11) krátkými běhy: nejvýš 20 sekund, nejvýš polovina vláken procesoru a nejvýš asi 1 GB paměti. Dne 25. 12. 2026 navíc na dvou počítačích doběhl celý hodinový test verze 1.0.1, na obou bez chyb: na tomto stolním počítači se všemi 12 vlákny a 19,7 GB paměti a na starém počítači s 32bitovými Windows 7 (Pentium D 3,40 GHz, 1,5 GB paměti, obrazovka 1024×768) se souborem pro Windows 7. Na obou běžela sestavení verze 1.0.1 z doby před posledními úpravami toho, jak se frekvence zobrazuje a zapisuje (na starém počítači i před úpravou českých textů); samotné testy jsou ve vydaných souborech stejné. Starý počítač už dříve toho dne asi minutu zkoušel poslední sestavení před verzí 1.0.0, také bez chyb. Co je ověřeno a co ne:

| Oblast | Stav |
|---|---|
| Test procesoru, test paměti a oba zároveň | Ověřeno krátkými běhy na jednom počítači. Procesor a paměť zároveň běžely také hodinu na dvou počítačích (viz řádek o plné zátěži) |
| Oba soubory, `TotalPcStressTest.exe` a `TotalPcStressTest-Win7.exe` | Oba ověřeny na tomto počítači, kde běží jako 64bitové programy: kontrolní výpočet při spuštění, desetisekundový test procesoru i paměti bez chyb a běh s vloženými chybami, které každý z nich našel |
| Běh jako 32bitový program | Ověřeno jen na 32bitových zkušebních sestaveních obou souborů na 64bitových Windows 11: tytéž tři zkoušky prošly a všechny výsledky výpočtů vyšly na bit stejně. Na skutečných 32bitových Windows běžel jen soubor pro Windows 7, na jednom počítači (viz další řádek). |
| Windows 7 | `TotalPcStressTest-Win7.exe` běžel na jednom počítači s Windows 7 Professional SP1 32bit (Pentium D, 1,5 GB paměti, obrazovka 1024×768), a to 25. 12. 2026; okno se na obrazovku vejde. V posledním sestavení před verzí 1.0.0 test procesoru i paměti s oběma vlákny a 552 MB paměti, ručně zastavený po 1 minutě 13 sekundách, nenašel žádnou chybu (2 úplné průchody paměti); dlaždice Teplota psala, že ji Windows neposkytují, a frekvence byla uvedena jako neznámá. Ve verzi 1.0.1 doběhl hodinový test procesoru i paměti s oběma vlákny a 564 MB paměti (37 % instalované) celý a bez chyb: 43 827 ověřených výpočtů, 97 úplných průchodů paměti, zapsáno a ověřeno 1,46 TB, žádná událost WHEA, počítač nezamrzl ani se nerestartoval. Frekvence byla po celou hodinu uvedena jako 3,38 GHz; pocházela z informací Windows o napájení, jak uvedl protokol. Tu hodinu běželo sestavení verze 1.0.1 z doby před jejími posledními úpravami (zobrazení a zápis frekvence, české texty); vydaný soubor `TotalPcStressTest-Win7.exe` na Windows 7 zatím neběžel. Na počítači s Windows 11 se tento zdroj ověřil vypnutím toho obvyklého. `TotalPcStressTest.exe` na Windows 7 vyzkoušen nebyl. |
| Strop paměti 32bitového programu | Na zkušebních sestaveních vyšel 1,0 až 1,2 GB a toto množství se skutečně podařilo přidělit a otestovat. Na skutečných 32bitových Windows 7 (počítač s Pentiem D) program naměřil 1,31 GB; tolik volné paměti ten počítač nemá, takže se tam testovalo 564 MB. |
| Staré procesory (Pentium 4 a D, Core 2, Athlon 64) a počítače s 1 až 2 GB paměti | Zatím jeden počítač: Pentium D s 1,5 GB paměti z řádku o Windows 7, kde test obsáhl 36 až 37 % instalované paměti a hodinový test skončil bez chyb. Ostatní neověřeno. |
| Plná zátěž všech vláken a běhy v řádu minut až hodin | Dva hodinové testy procesoru i paměti ve verzi 1.0.1 dne 25. 12. 2026, oba doběhly celé a bez chyb: na počítači s Windows 11 (Ryzen 5 5600X) všech 12 vláken se zátěží AVX, 1 902 105 ověřených výpočtů, průměrné vytížení 100 %, frekvence mezi 3,78 a 4,40 GHz, limit výkonu po celou dobu 100 %; na počítači s Windows 7 (Pentium D) obě vlákna bez AVX. Běhy delší než hodina zatím neověřeny. |
| Test téměř veškeré volné paměti (mnoho GB) včetně jejího zamknutí | Jeden běh: na počítači s Windows 11 se 19,7 GB (62 % z instalovaných 32 GB; volných bylo 22,0 GB a 1,60 GB zůstalo jako rezerva) přidělilo a zamklo za 12,2 sekundy a hodinu se testovalo bez chyb: 85 úplných průchodů, zapsáno a ověřeno 44,78 TB. Obsazení paměti se drželo mezi 88 a 94 %. Jiná množství a jiné počítače neověřeny. |
| Odhalení a hlášení chyb | Ověřeno na záměrně vložených chybách (jeden špatný výsledek, jeden změněný bit v paměti), ne na skutečně nestabilním počítači |
| Hlášení testu, který neskončil | Ověřeno násilným ukončením programu uprostřed testu. Případ „počítač se restartoval“ je ověřen jen podvrženým souborem se značkou, ne skutečným pádem: s časem, po kterém si Windows zapsala neočekávané vypnutí, bylo upozornění červené. Restart bez takového záznamu se na zkušebním počítači vyzkoušet nedal. |
| Zastavit | Trvalo 0,3 s při 1 GB testované paměti. S velkým množstvím paměti neměřeno. |
| Program omezený jen na některá vlákna procesoru (afinita procesu) | Ověřeno spuštěním programu omezeného na 2 z 12 vláken: test zatížil jen tato 2 a protokol to uvedl |
| Uspání počítače během testu | Zatím neověřeno |
| Zrušené vypínání Windows během testu a zpráva o neočekávané chybě programu | Zatím neověřeno |
| Lehká zátěž (jedno vlákno po druhém s pauzami) | Ověřeno na jednom počítači: vybraná vlákna se střídala po jednom a průměrné vytížení procesoru zůstalo zhruba na úrovni jediného vlákna. Vloženou chybu našla ve všech čtyřech kombinacích souboru a 32/64 bitů. Na počítači, který je při lehké zátěži opravdu nestabilní, vyzkoušena není, takže není dokázáno, že takovou závadu zachytí. |
| Poznámky o teple a škrcení | Limit výkonu se na zkušebním počítači četl a ve všech bězích včetně hodinového testu zůstal na 100 %. Nižší limit, vysoká teplota a záznam o omezení firmwarem (událost 37) byly jen napodobeny přepínačem; zkušební počítač nemá tepelnou zónu ani žádný takový záznam. Vynechání poznámky tam, kde čítač chybí, je ověřeno přepínačem, ne ve Windows 7. |
| Krátký výpadek údaje o frekvenci | V hodinovém testu na počítači s Windows 11 neměl jeden stavový řádek protokolu z 65 frekvenci (20 sekund po začátku testu, těsně po zamknutí 19,7 GB paměti), protože ji Windows v tu chvíli nesdělila. Program teď poslední změřenou frekvenci podrží asi 5 sekund. Ověřeno přepínačem, který čítač během testu zastaví: když se zastavil 6 sekund po začátku testu, stavový řádek v 10. sekundě frekvenci ještě měl; když se zastavil 2 sekundy po začátku, byl ten řádek bez ní. Na skutečném výpadku ani na Windows 7 zatím nevyzkoušeno. |
| Zastavit při první chybě | Ověřeno s vloženou chybou ve všech čtyřech kombinacích: dvacetisekundový test skončil po 3 sekundách |
| Notebooky: upozornění na baterii, zobrazení poklesu frekvence | Jen simulováno na stolním počítači, na skutečném notebooku neověřeno |
| Malé obrazovky (1366×768, 1280×720, 1024×768) a měřítko zobrazení 125 až 175 % | Simulováno menším oknem a většími písmy; na skutečné obrazovce vidět jen při 1024×768 (počítač s Windows 7), kam se okno vejde. Při šířce 1024 bodů a měřítku 125 % je vše dosažitelné, ale texty na dlaždicích jsou zkrácené. |
| Odkazy na spodním řádku okna (aktualizace, web projektu, podpora autora) | Ověřen vzhled. Otevření v prohlížeči zatím vyzkoušeno není. |
| Teplota z tepelné zóny ACPI | Neověřeno: zkušební počítač žádnou nemá |
| Událost WHEA, která se objeví během testu | Neověřeno: žádná nenastala, takže ani počítání, ani poznámka o tom, kdo chybu hlásí, nebyly vidět na skutečném záznamu |
| Procesory Intel, hybridní jádra P a E, více než 64 vláken | Jen starý Pentium D z řádku o Windows 7. Současné procesory Intel, hybridní jádra P a E a více než 64 vláken zatím neověřeny. |
| Procesory bez AVX | Jeden skutečný procesor bez AVX: Pentium D z řádku o Windows 7, kde test proběhl bez chyb. Jinak byla náhradní cesta spuštěna přepínačem na procesoru s AVX. |
| Windows 10 | Zatím neověřeno |
| Antivirové programy (zátěž AVX je malý kus strojového kódu, který si program vytvoří při spuštění) | Microsoft Defender nic nehlásil. Jiné produkty neověřeny. |

Zprávy z jiného hardwaru jsou velmi vítané, viz níže.

## Jak přispět

Hlášení chyb, nápady i pull requesty jsou vítané. Nejdřív si prosím přečtěte [CONTRIBUTING.md](CONTRIBUTING.md) (anglicky). Projekt spravuje [Petr Mlejnek](https://github.com/PetrMlejnek), který rozhoduje, co se začlení.

Nástroj chce být jednoduchou první kontrolou. Tester paměti spouštěný mimo Windows nenahrazuje.

Sesterský nástroj pro disky je [Total Disk Test](https://github.com/PetrMlejnek/total-disk-test).

## Podpořit autora

Program je zdarma a zdarma zůstane: nic v něm není zamčené a sám o peníze nikdy nežádá. Pokud vám pomohl, můžete autorovi poděkovat dobrovolným příspěvkem na [ko-fi.com/petrmlejnek](https://ko-fi.com/petrmlejnek). Stejný odkaz, **Podpořit autora**, je na spodním řádku okna. Příspěvek je poděkování; nezakládá nárok na podporu ani na záruku.

## Licence

[MIT](LICENSE). Program je poskytován bez jakékoli záruky. Používáte ho na vlastní riziko: test počítač silně zatíží a nestabilní počítač při něm může spadnout a přijít o neuloženou práci.

Na ikonu programu se licence nevztahuje. Znak na ní vychází z ochranné známky Petra Mlejnka a nesmí se používat nikde jinde. Podrobnosti jsou v souboru [TRADEMARK.md](TRADEMARK.md).
