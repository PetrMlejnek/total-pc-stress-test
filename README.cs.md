# Total PC Stress Test

Malý nástroj pro Windows, který zatíží procesor a paměť stolního počítače nebo notebooku a srozumitelně řekne, jestli počítač zůstal stabilní.

[English](README.md) · **Česky**

![Total PC Stress Test během společného testu procesoru a paměti](docs/screenshot-stress-test.png)

*Snímek je z anglického rozhraní, program umí i češtinu. Jde o krátkou ukázku, která zatěžuje 3 z 12 vláken procesoru a 1 GB paměti. Ve výchozím nastavení test zatíží všechna vlákna a téměř všechnu volnou paměť.*

Hodí se po osazení nové nebo použité paměti či procesoru, po zapnutí XMP/EXPO nebo přetaktování a tehdy, když počítač bez zjevné příčiny zamrzá nebo se restartuje. Je to jeden malý program, nic se neinstaluje a nepotřebuje oprávnění správce. Rozhraní je česky a anglicky.

> **Než test spustíte, uložte si rozdělanou práci.** Nestabilní počítač může během testu zamrznout nebo se restartovat a neuložená práce v ostatních programech by se ztratila. Test také zahřeje procesor, jak nejvíc dokáže, proto se ujistěte, že funguje chlazení.

## Co dělá

- **Test procesoru**: každé vlákno procesoru pořád dokola počítá úlohy, jejichž správný výsledek je předem známý, a každý výsledek se kontroluje. Každé vlákno testu je připoutané ke svému logickému procesoru, takže se chyba hlásí u konkrétního jádra. Zátěž spojuje výpočty AVX v plovoucí čárce, celočíselné výpočty a skalární plovoucí čárku na malých datech, které nejvíc hřejí, s prací na velkých blocích dat, která prověří procesor, řadič paměti a RAM dohromady.
- **Test paměti**: zabere volnou paměť, zamkne ji, aby ji Windows neodložil na disk, a na několika vláknech do ní pořád dokola zapisuje vzory a čte je zpět: náhodná data, samé nuly a samé jedničky, šachovnici, kráčející bit a adresu jako data. Jeden průchod je 27 přejezdů paměti. U každé chyby ohlásí adresu, zapsanou hodnotu a přečtenou hodnotu.
- **Tři režimy**: procesor i paměť zároveň, jen procesor, nebo jen paměť. Vyberete jeden, zvolíte dobu (10 minut až 8 hodin, nebo do zastavení) a stisknete **Spustit test**. **Zastavit** test během okamžiku ukončí.
- **Grafy** jako ve Správci úloh: celkové vytížení procesoru, vytížení každého vlákna procesoru a obsazení paměti, vždy s procenty. Frekvence procesoru je vidět jako číslo a jako druhá čára v grafu procesoru.
- **Hardwarové chyby, které během testu zaznamená Windows** (události WHEA-Logger), se počítají a zapisují do protokolu.
- **Protokol se ukládá na disk řádek po řádku.** Když počítač uprostřed testu zamrzne nebo se restartuje, program při dalším spuštění oznámí, že minulý test neskončil, a kdy se přerušil.
- **Teplota**, ale jen když ji Windows poskytuje bez ovladače (tepelná zóna ACPI). Hodně počítačů ji neposkytuje, zvlášť stolních, a program to pak napíše.

## Stolní počítače i notebooky

Nástroj funguje na obojím. Na notebooku:

- **Připojte nabíječku.** Na baterii procesor nejede naplno, takže test je mírnější, a baterie se rychle vybije. Program na běh z baterie upozorní, zopakuje to v okně před spuštěním testu, zapíše do protokolu a zmíní ve výsledku.
- **Pokles frekvence je běžný.** Notebook při plné zátěži obvykle sníží frekvenci procesoru, aby udržel teplotu a příkon v mezích. Není to chyba, ale zátěž je pak menší. Program pokles ukáže nad grafem procesoru, na dlaždici procesoru a jako oranžovou čáru v grafu, zapíše ho do protokolu a zmíní ve výsledku.
- **Malé obrazovky.** V nízkém okně, například na obrazovce 1366×768 nebo při zvětšeném zobrazení, se oba velké grafy zmenší nebo skryjí, aby se vešly grafy jednotlivých vláken.
- Položte notebook na pevnou podložku, aby měl volné větrací otvory.

## Stažení a spuštění

1. Stáhněte `TotalPcStressTest.exe` ze stránky [Releases](https://github.com/PetrMlejnek/total-pc-stress-test/releases). Pokud tam zatím žádné vydání není, sestavte si program sami, viz [Sestavení ze zdrojového kódu](#sestavení-ze-zdrojového-kódu).
2. Spusťte ho. Oprávnění správce není potřeba.
3. Zvolte, co testovat a jak dlouho, a stiskněte **Spustit test**.

Požadavky: 64bitové Windows 10 nebo 11. Program používá .NET Framework 4.x, který je součástí Windows, takže se nic neinstaluje. Na procesoru bez AVX program část zátěže s AVX vynechá a napíše to.

Na spodním řádku okna je vidět verze programu a autor. Odkaz **Aktualizace ke stažení** tam otevře v prohlížeči stránku Releases. Aktualizaci provedete tak, že stáhnete novější `TotalPcStressTest.exe` a starý soubor jím nahradíte; nastavení jazyka i protokoly zůstanou. Program sám se k internetu nikdy nepřipojuje: nekontroluje aktualizace a nic nikam neposílá. Verze je také uvedena na začátku každé uložené zprávy a každého protokolu.

## Jak počítač otestovat

1. Uložte si práci a zavřete ostatní programy.
2. Nechte zvoleno **Procesor i paměť**. Pro první pohled zvolte 10 minut. Než začnete věřit nové paměti nebo novému nastavení v BIOSu, zvolte hodinu nebo víc.
3. Stiskněte **Spustit test** a potvrďte upozornění.
4. Sledujte dlaždice **Výsledek** a **Nalezené chyby**. Test běží s nižší prioritou, aby se počítač dal dál používat, ale počítejte s tím, že bude reagovat pomalu.
5. Až test skončí, přečtěte si verdikt pod ukazatelem průběhu. **Uložit zprávu…** na záložce **Protokol** zapíše textovou zprávu s údaji o počítači, výsledkem a protokolem.

Nastavení na záložce **Test**:

| Nastavení | Co dělá |
|---|---|
| **Zátěž procesoru** | *Střídavě* (doporučeno) střídá 20 sekund největšího zahřátí a 10 sekund velkých dat. Zbylé dvě volby pouštějí jen jedno z toho. |
| **Zatížit vláken** | Ve výchozím stavu všechna. Menší počet zatíží nejdřív po jednom vlákně na každém jádře. |
| **Testovat paměti** | Ve výchozím stavu všechna volná paměť bez rezervy a program ukáže, kolik procent instalované paměti to je. Můžete zadat jiné množství. **Maximum** vrátí výchozí hodnotu. |

Rezerva zůstane volná, aby Windows a ostatní programy během testu nepřestaly reagovat. Je to 5 % paměti, nejméně 1 GB a nejvíce 4 GB (512 MB u počítačů se 4 GB paměti nebo méně).

## Jak číst výsledek

| Výsledek | Co znamená |
|---|---|
| **Chyby** | Nalezená chyba je spolehlivý nález: bezchybný počítač tyto výpočty a zápisy do paměti zvládne vždy. Počítač není stabilní. Vypněte v BIOSu XMP/EXPO a přetaktování, zkontrolujte chlazení a usazení modulů a paměťové moduly otestujte po jednom. |
| **Bez chyb** | Počítač v tomto testu pracoval správně. Zvyšuje to jistotu, ale stabilitu to nedokazuje. Čím déle test běží, tím víc vypovídá. |
| **Pozor** | Výpočty vyšly správně, ale Windows během testu zaznamenal hardwarové chyby (WHEA). Procesor nebo paměť je zachytily a opravily. Je to známka, že počítač pracuje na hraně. |
| **Zastaveno** | Předčasně zastavený test nic nezaručuje. |
| **Selhal** | Test paměti se nepodařilo spustit, protože Windows nepřidělil paměť, nebo selhal sám program. O počítači to nic neříká. |

Protokol uvádí každou chybu. U procesoru vlákno a jádro, očekávanou hodnotu a hodnotu, která vyšla. U paměti adresu, zapsanou hodnotu, přečtenou hodnotu a bity, které se liší. Podrobně se vypíše prvních 50 chyb procesoru na každém vlákně a prvních 200 chyb paměti, další se jen počítají.

Když počítač během testu zamrzne, restartuje se nebo ukáže modrou obrazovku, je to také výsledek: stabilní není. Program při dalším spuštění oznámí, že minulý test neskončil, kdy začal, kdy naposledy dal známku běhu a co si o tom zapsal Windows (neočekávané vypnutí, modrá obrazovka).

![Okno po testu, který našel chyby](docs/screenshot-errors.png)

*Chyby na tomto snímku byly vloženy záměrně vývojovým přepínačem, aby bylo vidět, jak se hlásí.*

## Co test pod Windows nemůže dokázat

- **Paměť, kterou právě používá Windows a spuštěné programy, otestovat nejde.** Program prověří jen volnou část a ukáže, kolik procent instalované paměti to je. Pro konečný verdikt o paměťovém modulu použijte tester, který se spouští z USB mimo Windows, například MemTest86 nebo Memtest86+. Ten vidí paměť celou.
- **Test bez chyb není důkaz.** Některé závady se projeví až po hodinách, při určité teplotě nebo při zátěži, kterou žádný test nenapodobí.
- **Adresa chyby paměti je adresa uvnitř programu.** Na kterém modulu chyba leží, Windows bez ovladače neprozradí. Testujte moduly po jednom.
- **Teploty jader nejsou programu bez ovladače dostupné.** Sledujte je programem od výrobce základní desky, notebooku nebo procesoru.
- **Zátěž používá AVX, ale ne AVX2, FMA ani AVX-512.** S těmito instrukcemi může procesor odebírat víc a hřát víc než při tomto testu.
- Grafická karta, disky a zdroj při grafické zátěži se netestují.

## Jazyk

Přepínač jazyka je vpravo nahoře. Při prvním spuštění se program řídí jazykem Windows: čeština pro češtinu a slovenštinu, jinak angličtina. Volba se ukládá.

## Soubory, které program zapisuje

Všechno je ve složce `%LOCALAPPDATA%\TotalPcStressTest`:

| Soubor | Obsah |
|---|---|
| `settings.ini` | Zvolený jazyk |
| `logs\` | Jeden protokol pro každý test, pojmenovaný podle data a času spuštění |
| `running.state` | Existuje jen po dobu testu. Podle něj program při dalším spuštění pozná test, který neskončil. |

## Příkazová řádka

| Parametr | Co dělá |
|---|---|
| `--lang en` nebo `--lang cs` | Použije pro toto spuštění daný jazyk. |

Další parametry slouží k vývoji a zkoušení. Jsou popsány v [CONTRIBUTING.md](CONTRIBUTING.md) (anglicky).

## Sestavení ze zdrojového kódu

Nejsou potřeba žádné vývojové nástroje. Sestavení používá kompilátor C#, který je součástí Windows.

```
build.cmd
```

Vedle skriptu vznikne `TotalPcStressTest.exe`.

## Stav projektu

Jde o ranou verzi. Všechno se zatím ověřovalo na jednom stolním počítači (AMD Ryzen 5 5600X, 32 GB DDR4, Windows 11) krátkými běhy: nejvýš 20 sekund, nejvýš polovina vláken procesoru a nejvýš 1 GB paměti. Co je ověřeno a co ne:

| Oblast | Stav |
|---|---|
| Test procesoru, test paměti a oba zároveň | Ověřeno krátkými běhy na jednom počítači |
| Plná zátěž všech vláken a běhy v řádu minut až hodin | Zatím neověřeno |
| Test téměř veškeré volné paměti (mnoho GB) včetně jejího zamknutí | Zatím neověřeno |
| Odhalení a hlášení chyb | Ověřeno na záměrně vložených chybách (jeden špatný výsledek, jeden změněný bit v paměti), ne na skutečně nestabilním počítači |
| Hlášení testu, který neskončil | Ověřeno násilným ukončením programu uprostřed testu. Případ „počítač se restartoval“ je ověřen jen podvrženým souborem se značkou, ne skutečným pádem. |
| Zastavit | Trvalo 0,3 s při 1 GB testované paměti. S velkým množstvím paměti neměřeno. |
| Notebooky: upozornění na baterii, zobrazení poklesu frekvence | Jen simulováno na stolním počítači, na skutečném notebooku neověřeno |
| Malé obrazovky (1366×768, 1280×720, 1024×768) a měřítko zobrazení 125 až 175 % | Jen simulováno menším oknem a většími písmy, ne na skutečných obrazovkách |
| Odkazy na spodním řádku okna (aktualizace, web projektu, podpora autora) | Ověřen vzhled. Otevření v prohlížeči zatím vyzkoušeno není. |
| Teplota z tepelné zóny ACPI | Neověřeno: zkušební počítač žádnou nemá |
| Událost WHEA, která se objeví během testu | Neověřeno: žádná nenastala |
| Procesory Intel, hybridní jádra P a E, více než 64 vláken | Zatím neověřeno |
| Procesory bez AVX | Náhradní cesta spuštěna jen přepínačem na procesoru s AVX |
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
