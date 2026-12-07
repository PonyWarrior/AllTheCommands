# Jak pomóc w projekcie

Każdy może zgłaszać zmiany. Nie potrzebujesz żadnych uprawnień do repo.

## Pull request krok po kroku

1. Zrób **fork** repo (przycisk *Fork* na GitHubie).
2. Sklonuj swój fork i utwórz gałąź na zmianę, np. `git switch -c moja-zmiana`.
3. Sklonuj [LECE](https://github.com/LocalExile/LocalExile-ClientExtender) obok tego repo (`..\LocalExile-ClientExtender`). Szczegóły są w [README](README.md#wymagania).
4. Zbuduj i uruchom testy:

   ```powershell
   dotnet build AllTheCommands.slnx -c Release
   dotnet test AllTheCommands.slnx -c Release --no-build
   ```

5. Wypchnij gałąź do swojego forka i otwórz **pull request do `main`**.

## Co dzieje się z PR

- CI (workflow `build`) automatycznie buduje projekt i uruchamia testy. PR da się scalić dopiero, gdy ten check przejdzie.
- Właściciel repo przegląda zmiany i decyduje o scaleniu.
- Jedna zmiana na PR i krótki opis „co i dlaczego” bardzo ułatwiają przegląd.

## Licencja

Wysyłając PR, zgadzasz się, że Twój wkład jest udostępniany na licencji [MIT](LICENSE), tak jak reszta projektu.
