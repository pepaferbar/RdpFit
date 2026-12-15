# RdpFit

Klient vzdálené plochy (mstscax ActiveX), jehož okno:

- vyplní **pracovní plochu** monitoru – hlavní panel zůstane vidět,
- má standardní **záhlaví** (minimalizovat / zavřít), ale **žádné okraje**,
- po přetažení za záhlaví na jiný monitor se na něj samo přichytí (také po změně rozlišení, DPI nebo posunu hlavního panelu),
- **pamatuje si monitor** zvlášť pro každou kombinaci připojených monitorů (jen notebook / dokovačka A / dokovačka B…) a příště se otevře na něm; pokud tam není, otevře se na monitoru s kurzorem (`%APPDATA%\RdpFit\monitors.json`),
- mění **rozlišení vzdálené relace podle velikosti okna** (dynamické rozlišení, žádný scaling); měřítko odpovídá DPI monitoru,
- podle nastavení připojení přesměrovává **místní zdroje**: schránku (text i soubory, výchozí zapnuto), tiskárny a zvuk – přehrávání i mikrofon (výchozí vypnuto).

## Sestavení a spuštění

```powershell
dotnet build
dotnet run --project src\RdpFit
```

Před sestavením zavřete běžící RdpFit (jinak nejde přepsat `RdpFit.exe`).

Verze se zvětšuje s každým sestavením (`1.0.<rok><den v roce>.<hodina><minuta>`) a je vidět vlevo dole v okně připojení.

Vyžaduje .NET 6 SDK (`net6.0-windows`). Interop knihovny v `lib\` jsou vygenerované příkazem
`AxImp.exe %windir%\System32\mstscax.dll` (Windows SDK, NETFX Tools).

## GitHub build a vydání

GitHub Actions se spouští ručně (GitHub → Actions → *Build and release* → *Run workflow*) nebo příkazem `gh workflow run release.yml`. Sestaví aplikaci na Windows pro .NET 6 a .NET 10, verzi vezme z `RdpFit.csproj` (v českém čase), sám vytvoří tag `v<verze>` (např. `v1.0.26349.1004`) a vydání. Tag se tedy nevytváří ručně.

K tagu vznikne GitHub Release se ZIPy pro .NET 6 a .NET 10. Projekt cílí na .NET 6; verzi pro .NET 10 sestaví jen GitHub ze stejných zdrojů (`-p:AppTargetFramework=net10.0-windows`) a lokálně se neověřuje. Jsou to framework-dependent balíčky pro Windows x64, takže cílový počítač musí mít nainstalovaný odpovídající .NET Desktop Runtime. Verze aplikace v balíčcích odpovídá tagu. Podpora .NET 6 od Microsoftu skončila, pro běžné používání proto doporučujeme balíček pro .NET 10.

## Skupiny, připojení a hesla

- Připojení jsou uspořádaná do **skupin** (např. prostředí AKC, INT). Vedle skupin lze mít **připojení bez skupiny**.
  Pořadí skupin i připojení se mění šipkami.
- Připojení má **název** (nepovinný), **skupinu** (lze změnit, i na „bez skupiny“), **server**, **port** (výchozí 3389),
  **uživatele**, **heslo** a místní zdroje. Adresa serveru se ukládá malými písmeny; `server:3390` zapsaný do pole Server
  se rozdělí do polí Server a Port. Výchozí port se neukládá, takže `server` a `server:3389` jsou totéž připojení.
- Skupina má společný **uživatel a heslo**. Připojení s prázdným uživatelem používá účet i heslo skupiny a vlastní heslo mít nemůže.
  Připojení s vlastním uživatelem má vlastní heslo.
- Strom (skupiny s připojeními a připojení bez skupiny): `%APPDATA%\RdpFit\connections.json`. Každé připojení má stálé `Id`.
- Heslo skupiny: Správce pověření Windows, obecné pověření `RdpFit:GROUP/<skupina>`. Změna názvu skupiny heslo přesune; změna uživatele staré heslo smaže.
- Vlastní heslo připojení: obecné pověření `RdpFit:CONN/<Id>`. Změna serveru, portu nebo skupiny heslo zachová; změna uživatele staré heslo smaže.
- Heslo je nepovinné – pokud není uložené, zeptá se na přihlašovací údaje Windows při připojení.
- Sbalení a rozbalení skupin ve stromu se pamatuje (`%APPDATA%\RdpFit\tree-state.json`, jen seznam sbalených skupin; soubor
  vznikne až po prvním ručním sbalení). Při návratu z relace se zobrazí naposledy použité připojení, i když je jeho skupina sbalená.
- Neuložené změny v editoru: při přepnutí výběru, založení nové položky nebo zavření se dialog zeptá, zda je uložit.
  „Zapomenout heslo“ je také změna – heslo se smaže až uložením.
- Načtení nic nezahodí: skupina s prázdným nebo stejným názvem se přejmenuje (s upozorněním), duplicitní připojení
  a připojení bez adresy zůstanou.
- Více oken RdpFit najednou: uložení se odmítne, pokud seznam mezitím změnilo jiné okno; dialog pak načte aktuální verzi.
  Poškozený `connections.json` se odloží jako `connections.corrupt-<datum>.json` a nepřepíše se.
- Starší `profiles.json` (verze bez skupin) se při prvním spuštění převede na připojení bez skupiny, včetně hesel
  (`RdpFit:TERMSRV/...` → `RdpFit:CONN/<Id>`); poté se přejmenuje na `profiles.migrated.json`.

## Jump List

Pravé tlačítko na ikoně RdpFit na hlavním panelu zobrazí připojení po skupinách ve stejném pořadí jako ve stromu,
připojení bez skupiny v kategorii „Bez skupiny“. Všechny položky lze připnout. Volba spustí RdpFit s `--connect <Id>`
a připojí se rovnou, bez dialogu. Seznam se obnoví při každé změně; zapisuje se přímo přes Windows API (`ICustomDestinationList`).

## Poznámky

- Dynamická změna rozlišení vyžaduje server Windows 8.1 / Server 2012 R2 nebo novější.
- Klávesové zkratky Windows (Win, Alt+Tab) zůstávají na lokálním počítači.

## Licence

MIT, viz [LICENSE](LICENSE).
