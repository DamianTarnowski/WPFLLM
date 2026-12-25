# WPFLLM

**Znajdź fragment, sprawdź jego kontekst i wstaw cytat do rozmowy.** WPFLLM przeszukuje pliki na komputerze i czyta notatki z projektu [LLM Memory](https://github.com/DamianTarnowski/llm-memory). Na początek wystarczy Windows x64. Przykład działa bez konta, modelu i internetu.

**[Pobierz wersję dla Windows x64](https://github.com/DamianTarnowski/WPFLLM/releases/download/v2.0.0/WPFLLM-v2.0.0-win-x64.zip)** · [Suma SHA-256](https://github.com/DamianTarnowski/WPFLLM/releases/download/v2.0.0/SHA256SUMS.txt) · [Prywatność](PRIVACY.md) · [English](README.md)

[![Polski widok Źródła z podświetloną instrukcją wejścia do obserwatorium po 22:00.](docs/assets/sources-pl.png)](docs/assets/sources-pl.png)

## Którą bramą wejść po 22:00?

1. Wypakuj **cały ZIP** do nowego folderu. W środku jest też środowisko .NET. Uruchom `Open demo.cmd` lub wpisz w PowerShell `.\WPFLLM.exe --demo`.
2. Wybierz **Settings**, a potem **Polski**. Wróć do **Źródeł** i wybierz **Przykład**. Wpisz `nocne wejście 22:00`.
3. Przewodnik podpowie, że trzeba skorzystać ze wschodniej bramy. Kolejny wiersz mówi o dwukrotnym użyciu dzwonka. Przesuń suwak limitu danych i zobacz, jaki fragment się zmieści.
4. Wybierz **Sprawdź ponownie**, a następnie **Wstaw do czatu**. Cytat z nazwą dokumentu i zakresem trafi do szkicu. Sam decydujesz, czy go wysłać.

Profil demonstracyjny znika po zwykłym zamknięciu programu. Do pracy z własną biblioteką użyj `WPFLLM.exe`. Przed aktualizacją z wersji 1.x zamknij aplikację i zrób prywatną kopię folderu `%LOCALAPPDATA%\WPFLLM`. Pierwsze otwarcie może potrwać dłużej, bo program odbudowuje indeks tekstowy.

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

```powershell
git clone https://github.com/DamianTarnowski/WPFLLM.git
cd WPFLLM
dotnet restore WPFLLM.sln --locked-mode
dotnet build WPFLLM.sln -c Release --no-restore
dotnet test WPFLLM.Tests/WPFLLM.Tests.csproj -c Release --no-build
dotnet run --project WPFLLM.csproj -c Release --no-build -- --demo
```

[Jak działa wybór cytatów](docs/ARCHITECTURE.md#evidence-window) · [Testy i Kombajn](docs/TESTING.md) · [Historia zmian](CHANGELOG.md) · [Licencja MIT](LICENSE)
