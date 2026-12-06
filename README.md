# AllTheCommands

Mod do **LocalExile** (Path of Exile 3.29) zrobiony na **LECE** (LocalExile Client Extender) jako mod dwustronny (Tier 2: serwer + klient). Dodaje w grze okno z komendami LocalExile, które odpala się jednym kliknięciem.

## Wymagania

- .NET 10 SDK
- Klon [LECE](https://github.com/LocalExile/LocalExile-ClientExtender) obok tego repo: `..\LocalExile-ClientExtender`. Inną ścieżkę podajesz przez `-p:LeceRoot=...`.
- LocalExile z klientem 3.29.3c lub 3.29.3d i włączonym LECE w Waypoint, bo bez tego klient nie załaduje części klienckiej moda.

## Struktura

```text
mod.json, settings.json   manifest Waypoint + ustawienia
src/Shared/               protokół (rekordy wiadomości, stałe)
src/Server/               połowa serwerowa -> all-the-commands.dll (ServerBridge)
src/Client/               połowa kliencka -> all-the-commands.Client.dll (Client.Sdk)
client/                   pliki .ui wgrywane do klienta
tools/Installer/          instalator (WaypointModInstaller z LECE)
scripts/deploy.ps1        build + walidacja + instalacja
```

## Budowanie i instalacja

```powershell
./scripts/deploy.ps1 -AuditOnly   # sam build i walidacja, bez zmian w grze
./scripts/deploy.ps1              # instalacja do D:\LocalExile-src (instalacja z włączonym LECE)
```

W grze okno otwiera się przyciskiem **All The Commands** (HUD, prawy górny róg) albo klawiszem **Insert**.
