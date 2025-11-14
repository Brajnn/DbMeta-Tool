## DbMetaTool – narzędzie do zarządzania metadanymi Firebird 5.0

DbMetaTool to narzędzie konsolowe umożliwiające:

* budowanie nowej bazy danych Firebird 5.0 na podstawie zestawu skryptów SQL

* eksport metadanych (domen, tabel, procedur) z istniejącej bazy

* aktualizację struktury istniejącej bazy na podstawie skryptów

Narzędzie działa z Firebird 5.0, który nie wspiera już tworzenia bazy przez API (CreateDatabase).
Z tego powodu konieczne było wykorzystanie narzędzia ISQL, które jest oficjalnym mechanizmem Firebirda do wykonywania poleceń SQL i tworzenia nowych baz danych.

##  Wymagania

Aby narzędzie działało poprawnie, wymagane jest:

#### ✔ Zainstalowany i uruchomiony Firebird 5.0

#### ✔ Dostępne narzędzie isql

Program automatycznie:

* szuka isql.exe w zmiennej PATH 

* sprawdza standardowe lokalizacje Firebirda 

* sprawdza lokalizacje typowe dla Linux/Docker 

#### Nie ma potrzeby konfigurowania PATH.

#### ✔ Uprawnienia SYSDBA (domyślne)

W połączeniu używane są dane:
```
User=sysdba
Password=masterkey
```

To jest domyślne hasło Firebirda - użytkownik może je zmienić.


## Instalacja / uruchamianie EXE

Po zbudowaniu projektu (.NET 8), plik wykonywalny znajduje się w:
```
bin\Release\net8.0\
```

Aby uruchomić narzędzie, przejdź do katalogu z plikiem EXE:
```
cd C:\ścieżka\do\bin\Release\net8.0\
```

A następnie wykonaj:
```
DbMetaTool ...
```

(w Windows nie trzeba dopisywać .exe)

## Przykładowe użycie
### 1. Budowanie nowej bazy danych

```
DbMetaTool build-db --db-dir "C:\FBDB" --scripts-dir "D:\MetaScripts"
```

Plik bazy zostanie utworzony w:

```
C:\FBDB\GeneratedDB.fdb
```
Tworzy pustą bazę GeneratedDB.fdb, a następnie wykonuje skrypty:

*  domains.sql  

*  tables.sql 

* procedures.sql 
<br>

### 2. Eksport metadanych do plików SQL

```
DbMetaTool export-scripts --connection-string "Database=C:\FBDB\GeneratedDB.fdb;User=sysdba;Password=masterkey;DataSource=localhost;" --output-dir "D:\Export"
```

W katalogu docelowym pojawią się:

* domains.sql

* tables.sql

* procedures.sql


### 3. Aktualizacja istniejącej bazy na podstawie skryptów

Aktualizacja odbywa się przez ISQL, dzięki czemu operacje są w pełni zgodne z Firebird 5.0.
```
DbMetaTool update-db --connection-string "Database=C:\FBDB\GeneratedDB.fdb;User=sysdba;Password=masterkey;DataSource=localhost;" --scripts-dir "C:\Export"
```

#### Warunek ścieżka <b> C:\Export </b> musi istnieć.

## Wymagany Connection String

Connection string Firebird 5.0 powinien zawierać:

* Database – pełna ścieżka do pliku .fdb

* User – zwykle SYSDBA

* Password – zwykle masterkey

* DataSource – host serwera (localhost / IP)

* Dialect – rekomendowane 3

Przykład:
```
Database=C:\FBDB\GeneratedDB.fdb;User=sysdba;Password=masterkey;DataSource=localhost;Dialect=3;
```
## Dlaczego użycie ISQL jest konieczne?

Firebird 5.0 usunął możliwość programowego tworzenia bazy przez API (CreateDatabase).
Jednym z oficjalnych sposobów tworzenia nowej bazy jest korzystanie z **ISQL**.

Dlatego narzędzie:

1. generuje plik create_db.sql

2. uruchamia isql.exe, aby utworzyć bazę

3. wykonuje skrypty w odpowiedniej kolejności

Takie podejście jest w pełni zgodne z wymaganiami Firebird 5.

## Struktura skryptów

Narzędzie zakłada, że w katalogu skryptów znajdują się:
```
domains.sql
tables.sql
procedures.sql
```

W takiej kolejności są również wykonywane.
