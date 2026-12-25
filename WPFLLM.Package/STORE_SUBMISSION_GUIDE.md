# Projekt pakietu MSIX

Wersja 2.0 jest udostępniana na GitHubie jako samodzielny [ZIP dla Windows x64](https://github.com/DamianTarnowski/WPFLLM/releases/latest). Instrukcje jego budowy i kontroli opisuje [procedura wydania](../docs/TESTING.md#package). Ten katalog zawiera osobny projekt dla opiekuna publikacji w Microsoft Store.

## Przygotowanie

1. Na Windows przygotuj Visual Studio z obsługą .NET 11, WPF oraz projektu Windows Application Packaging. Użyj środowiska z odpowiednim Windows SDK.
2. Otwórz `WPFLLM.sln` i do lokalnej kopii rozwiązania dodaj istniejący projekt `WPFLLM.Package\WPFLLM.Package.wapproj`. Zwykła kompilacja programu pozostaje niezależna od narzędzi MSIX.
3. Porównaj tożsamość w [manifeście](Package.appxmanifest) z wpisem w Partner Center. Przygotuj wydanie x64. Kompilację, podpisywanie i uprawnienia do publikacji obsługuje właściciel wpisu. Klucze i certyfikaty pozostają poza repozytorium.
4. Przed przekazaniem pakietu do sklepu sprawdź instalację, aktualizację, działanie profilu użytkownika i odinstalowanie na oddzielnym profilu testowym Windows.
5. Użyj [opisów](StoreListings.md) oraz aktualnych zrzutów z [biblioteki demonstracyjnej](../docs/assets). Wskaż [informacje o prywatności](https://github.com/DamianTarnowski/WPFLLM/blob/main/PRIVACY.md).

Publikacja w Microsoft Store stanowi oddzielny proces. Testy ZIP nie potwierdzają działania MSIX. [Starsza instrukcja dla serii 1.x](https://github.com/DamianTarnowski/WPFLLM/blob/9e9f622/WPFLLM.Package/STORE_SUBMISSION_GUIDE.md) pozostaje w historii.
