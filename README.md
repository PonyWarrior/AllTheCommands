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
./scripts/deploy.ps1              # instalacja do D:\LocalExile-src (instalacja z włączonym LECE) + restart gry
./scripts/deploy.ps1 -NoRestart   # instalacja bez zamykania gry
```

Serwer przeładowuje moda sam (hot reload), więc skrypt restartuje tylko klienta (`Game.patched.exe`) z tym samym `--patching-server`, co działająca gra.

W grze okno otwiera się przyciskiem **Commands** (HUD, prawy górny róg) albo klawiszem **Insert**.

## Zakładka GM Commands

- Lista komend przychodzi z serwera: to dokładnie te komendy, które rejestruje mod `gm-commands`. Kliknięcie uruchamia komendę tą samą drogą co wpisanie jej na czacie, a odpowiedź pojawia się w oknie, na czacie i w powiadomieniu.
- Komendy są pogrupowane w kategorie i mają wyszukiwarkę, filtr kategorii oraz podpowiedzi po najechaniu.
- Parametry ustawiasz w polach tekstowych i listach wyboru. Pola typu przedmiot, potwór, obszar, gem, statystyka, NPC i flaga questu podpowiadają wartości z katalogów serwera.
- Komendy destrukcyjne (reset pasywek, kill, despawn itd.) wymagają drugiego kliknięcia.
- Wygląd i parametry komend opisuje [CommandCatalog.cs](src/Client/GmCommands/CommandCatalog.cs). Komenda, której tam nie ma, i tak się pokaże, w kategorii „Other”.

## Nowa zakładka

Zaimplementuj `ITabPage` ([src/Client/Ui/ITabPage.cs](src/Client/Ui/ITabPage.cs)) i dopisz jej fabrykę w `TabFactories` w [AllTheCommandsClientMod.cs](src/Client/AllTheCommandsClientMod.cs).

## Diagnostyka plików .ui

Gdy gra nie wczyta layoutu, w `logs\nativemods-shim.log` jest tylko `0xE06D7363`, bez numeru linii. Wtedy:

1. Podziel plik na kawałki w `client/Metadata/UI/Mods/all-the-commands/probe/<nazwa>.ui`. Każdy kawałek ma mieć własne id roota.
2. Zainstaluj: `./scripts/deploy.ps1 -NoRestart`.
3. Uruchom grę ze zmienną `ATC_UI_PROBE=<nazwa1>,<nazwa2>`. Na ekranie logowania mod wczyta każdy kawałek i zapisze w logu `[probe] OK/FAIL`.

Znane pułapki 3.29: `max_length` na `TextBox` wywala parser, więc limit ustawia się w kodzie przez `ITextBox.MaxLength`. Pola tekstowe deklaruj jak w przykładach LECE: `font = Fonts[ "TextBox" ].Normal;` i `caret_colour = Colours.White;`.

## Współtworzenie i licencja

Pull requesty są mile widziane. Jak je przygotować, opisuje [CONTRIBUTING.md](CONTRIBUTING.md). Projekt jest na licencji [MIT](LICENSE).
