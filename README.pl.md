# WPFLLM

**Znajdź fragment, sprawdź jego kontekst i wstaw cytat do rozmowy.** WPFLLM przeszukuje pliki na komputerze i czyta notatki z projektu [LLM Memory](https://github.com/DamianTarnowski/llm-memory). Na początek wystarczy Windows x64. Przykład działa bez konta, modelu i internetu.

**[Pobierz wersję dla Windows x64](https://github.com/DamianTarnowski/WPFLLM/releases/download/v2.0.0/WPFLLM-v2.0.0-win-x64.zip)** · [Suma SHA-256](https://github.com/DamianTarnowski/WPFLLM/releases/download/v2.0.0/SHA256SUMS.txt) · [Przykład w przeglądarce](#sprawdź-cytat-w-przeglądarce) · [Prywatność](PRIVACY.md) · [English](README.md)

[![Polski widok Źródła z podświetloną instrukcją wejścia do obserwatorium po 22:00.](docs/assets/sources-pl.png)](docs/assets/sources-pl.png)

## Którą bramą wejść po 22:00?

1. Wypakuj **cały ZIP** do nowego folderu. W środku jest też środowisko .NET. Uruchom `Open demo.cmd` lub wpisz w PowerShell `.\WPFLLM.exe --demo`.
2. Wybierz **Settings**, a potem **Polski**. Wróć do **Źródeł** i wybierz **Przykład**. Wpisz `nocne wejście 22:00`.
3. Przewodnik podpowie, że trzeba skorzystać ze wschodniej bramy. Kolejny wiersz mówi o dwukrotnym użyciu dzwonka. Przesuń suwak limitu danych i zobacz, jaki fragment się zmieści.
4. Wybierz **Sprawdź ponownie**, a następnie **Wstaw do czatu**. Cytat z nazwą dokumentu i zakresem trafi do szkicu. Sam decydujesz, czy go wysłać.

Profil demonstracyjny znika po zwykłym zamknięciu programu. Do pracy z własną biblioteką użyj `WPFLLM.exe`. Przed aktualizacją z wersji 1.x zamknij aplikację i zrób prywatną kopię folderu `%LOCALAPPDATA%\WPFLLM`. Pierwsze otwarcie może potrwać dłużej, bo program odbudowuje indeks tekstowy.

## Sprawdź cytat w przeglądarce

[![Wyszukiwanie „wejscie” zwraca oryginalną pisownię „wejście”. Cytat jest podświetlony w tekście przewodnika.](docs/assets/observatory-pl.png)](docs/observatory.html)

Otwórz `docs/observatory.html` z tej gałęzi albo pobierz plik z GitHuba przyciskiem **Download raw file**. Wybierz **PL**. Strona działa bez internetu i zawiera dziesięć wyników z rzeczywistego wyszukiwania w przykładowych bibliotekach SQLite. Wersja dla Windows podlinkowana wyżej to wydanie 2.0.0. Poprawki wyszukiwania i nowy przykład są na tej gałęzi.

**Sprawdź sam.** Przy limicie 256 bajtów nie mieści się żaden pasujący wiersz. Przy 320 zapytanie `wejscie` odnajduje instrukcję z oryginalnym słowem „wejście”. Przy 420 zmieści się też wskazówka o dzwonku. Wybierz **Porównaj ze źródłem**, żeby sprawdzić cytat na zapisanej kopii.

Jeśli masz SDK .NET 11, uruchom wyszukiwanie od nowa w terminalu. Zacznij w katalogu głównym repozytorium.

1. `cd tools/Passages`
2. `dotnet run -- pl 320 wejscie`
3. `dotnet run -- pl 420 wejscie --withdraw`

Ostatnie polecenie usuwa dokument wyłącznie z tymczasowej biblioteki demonstracyjnej. Program sprawdza, czy poprzedni cytat utracił potwierdzenie. Przy kolejnym uruchomieniu przykładowa biblioteka powstaje od nowa.

[Plik HTML](docs/observatory.html) · [Jak program wybiera wiersz](docs/PASSAGES.md#why-the-range-matters) · [Kod przykładu](tools/Passages/Program.cs)

## Pliki i wspólne notatki

**Moje pliki.** Skrót **Ctrl+K** prowadzi do wyszukiwarki. Możesz dodać plik tekstowy, Markdown, CSV, JSON, XML, HTML, PDF z warstwą tekstową lub DOCX. Program szuka w lokalnej kopii tekstu. Po zmianie oryginalnego pliku zaimportuj go ponownie. Potwierdzenie dotyczy zgodności cytatu z zapisaną treścią.

**LLM Memory.** Wybierz **Źródła**, następnie **LLM Memory** i **Ustawienia połączenia**. Włącz odczyt, wpisz adres serwera i zwykły klucz projektu. Adres lokalnego przykładu to `http://localhost:5221`. Zapisz ustawienia. Wróć do Źródeł i wyszukaj słowa z aktywnej notatki. Zapytanie, sprawdzany cytat i identyfikator notatki trafiają do wybranego serwera. Zmiana klucza unieważnia poprzednie wyniki. [Instrukcja połączenia](docs/MEMORY.md)

## Modele i dane

- Tekst możesz przeszukiwać bez modelu. Do rozmów lokalnych służy Phi-3 Mini, a do wyszukiwania znaczeniowego cztery warianty E5. Pobieranie wag wymaga internetu. [Modele](docs/EMBEDDINGS.md)
- [Ziarno](https://github.com/DamianTarnowski/ziarno-net) obsługuje zewnętrzne modele. Wybrany dostawca dostaje tekst potrzebny do danej operacji. Po błędzie lokalnym aplikacja nie przełącza się samoczynnie na usługę sieciową.
- Tytuły rozmów są opcjonalne. Możesz zatwierdzać propozycje lub włączyć ich automatyczne nadawanie. Oba tryby pozwalają cofnąć zmianę.
- Klucze zapisywane w wersji 2.0 chroni konto Windows. Rozmowy, pliki, historia tytułów i eksporty pozostają zwykłymi danymi lokalnymi. Chroń także kopie zapasowe.

## Kod źródłowy

Do kompilacji potrzebujesz [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0).

Polecenia kompilują wersję .NET 11 z gałęzi `codex/portfolio`. Wydanie 2.0 w pliku ZIP pochodzi z osobnej kompilacji. Jeśli masz już tę wersję kodu, pomiń pierwsze dwa polecenia.

1. `git clone --branch codex/portfolio https://github.com/DamianTarnowski/WPFLLM.git`
2. `cd WPFLLM`

```powershell
dotnet restore WPFLLM.sln --locked-mode
dotnet build WPFLLM.sln -c Release --no-restore
dotnet test WPFLLM.Tests/WPFLLM.Tests.csproj -c Release --no-build
dotnet run --project WPFLLM.csproj -c Release --no-build -- --demo
```

[Jak działa wybór cytatów](docs/ARCHITECTURE.md#evidence-window) · [Testy i Kombajn](docs/TESTING.md) · [Historia zmian](CHANGELOG.md) · [Licencja MIT](LICENSE)
