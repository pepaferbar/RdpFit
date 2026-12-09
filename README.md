# RdpFit

Klient vzdálené plochy (mstscax ActiveX), jehož okno:

- vyplní **pracovní plochu** monitoru – hlavní panel zůstane vidět,
- má standardní **záhlaví** (minimalizovat / zavřít), ale **žádné okraje**,
- po přetažení za záhlaví na jiný monitor se na něj samo přichytí (také po změně rozlišení, DPI nebo posunu hlavního panelu),
- **pamatuje si monitor** zvlášť pro každou kombinaci připojených monitorů (jen notebook / dokovačka A / dokovačka B…) a příště se otevře na něm; pokud tam není, otevře se na monitoru s kurzorem (`%APPDATA%\RdpFit\monitors.json`),
- mění **rozlišení vzdálené relace podle velikosti okna** (dynamické rozlišení, žádný scaling); měřítko odpovídá DPI monitoru,
- podle profilu přesměrovává **místní zdroje**: schránku (text i soubory, výchozí zapnuto), tiskárny a zvuk – přehrávání i mikrofon (výchozí vypnuto).

## Sestavení a spuštění

```powershell
dotnet build
dotnet run --project src\RdpFit
```

Před sestavením zavřete běžící RdpFit (jinak nejde přepsat `RdpFit.exe`).

Vyžaduje .NET 6 SDK (`net6.0-windows`). Interop knihovny v `lib\` jsou vygenerované příkazem
`AxImp.exe %windir%\System32\mstscax.dll` (Windows SDK, NETFX Tools).

## Profily a hesla

- Profily (název, server, uživatel, místní zdroje): `%APPDATA%\RdpFit\profiles.json`.
- Hesla: Správce pověření Windows, obecné pověření `RdpFit:TERMSRV/<server>|<uživatel>`.
- Server lze zadat i s portem: `server:3390`.
- Heslo je nepovinné – pokud není zadané ani uložené, zeptá se na přihlašovací údaje Windows při připojení.

## Poznámky

- Dynamická změna rozlišení vyžaduje server Windows 8.1 / Server 2012 R2 nebo novější.
- Klávesové zkratky Windows (Win, Alt+Tab) zůstávají na lokálním počítači.
