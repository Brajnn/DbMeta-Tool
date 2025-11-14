using FirebirdSql.Data.FirebirdClient;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace DbMetaTool
{
    public static class Program
    {
        // Przykładowe wywołania:
        // DbMetaTool build-db --db-dir "C:\db\fb5" --scripts-dir "C:\scripts"
        // DbMetaTool export-scripts --connection-string "..." --output-dir "C:\out"
        // DbMetaTool update-db --connection-string "..." --scripts-dir "C:\scripts"
        public static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                Console.WriteLine("Użycie:");
                Console.WriteLine("  build-db --db-dir <ścieżka> --scripts-dir <ścieżka>");
                Console.WriteLine("  export-scripts --connection-string <connStr> --output-dir <ścieżka>");
                Console.WriteLine("  update-db --connection-string <connStr> --scripts-dir <ścieżka>");
                return 1;
            }

            try
            {
                var command = args[0].ToLowerInvariant();

                switch (command)
                {
                    case "build-db":
                        {
                            string dbDir = GetArgValue(args, "--db-dir");
                            string scriptsDir = GetArgValue(args, "--scripts-dir");

                            BuildDatabase(dbDir, scriptsDir);
                            Console.WriteLine("Baza danych została zbudowana pomyślnie.");
                            return 0;
                        }

                    case "export-scripts":
                        {
                            string connStr = GetArgValue(args, "--connection-string");
                            string outputDir = GetArgValue(args, "--output-dir");

                            ExportScripts(connStr, outputDir);
                            Console.WriteLine("Skrypty zostały wyeksportowane pomyślnie.");
                            return 0;
                        }

                    case "update-db":
                        {
                            string connStr = GetArgValue(args, "--connection-string");
                            string scriptsDir = GetArgValue(args, "--scripts-dir");

                            UpdateDatabase(connStr, scriptsDir);
                            Console.WriteLine("Baza danych została zaktualizowana pomyślnie.");
                            return 0;
                        }

                    default:
                        Console.WriteLine($"Nieznane polecenie: {command}");
                        return 1;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Błąd: " + ex.Message);
                return -1;
            }
        }

        private static string GetArgValue(string[] args, string name)
        {
            int idx = Array.IndexOf(args, name);
            if (idx == -1 || idx + 1 >= args.Length)
                throw new ArgumentException($"Brak wymaganego parametru {name}");
            return args[idx + 1];
        }

        // -------------------------------------------------------------
        // 1. Budowanie bazy danych z plików skryptów
        // -------------------------------------------------------------
        /// <summary>
        /// Tworzy nową bazę Firebird 5.0 i wykonuje skrypty metadanych
        /// (domeny, tabele, procedury) w ustalonej kolejności.
        /// </summary>
        public static void BuildDatabase(string databaseDirectory, string scriptsDirectory)
        {
            Directory.CreateDirectory(databaseDirectory);
            if (!Directory.Exists(scriptsDirectory))
                throw new DirectoryNotFoundException($"Brak katalogu skryptów: {scriptsDirectory}");

            string dbPath = Path.Combine(databaseDirectory, "GeneratedDB.fdb");

            Console.WriteLine($"Tworzenie pustej bazy: {dbPath}");

            // Firebird 5 nie wspiera CreateDatabase przez API -> tworzymy bazę przez ISQL
            string createSql = Path.Combine(databaseDirectory, "create_db.sql");
            File.WriteAllText(createSql,
                $"CREATE DATABASE '{dbPath.Replace("\\", "/")}' USER 'SYSDBA' PASSWORD 'masterkey';");

            RunIsql(createSql);

            Console.WriteLine("Wykonywanie skryptów metadanych...");

            // kolejność wymagana przez polecenie
            string[] order = { "domains.sql", "tables.sql", "procedures.sql" };

            foreach (var file in order)
            {
                string path = Path.Combine(scriptsDirectory, file);
                if (!File.Exists(path))
                {
                    Console.WriteLine($"Brak pliku: {file} (pomijam)");
                    continue;
                }

                Console.WriteLine($" -> {file}");
                try
                {
                    RunIsql(path, dbPath);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Błąd w {file}: {ex.Message}");
                }
            }

        }


        // -------------------------------------------------------------
        // 2. Eksport metadanych z istniejącej bazy
        // -------------------------------------------------------------
        public static void ExportScripts(string connectionString, string outputDirectory)
        {
            Directory.CreateDirectory(outputDirectory);

            using var conn = new FbConnection(connectionString);
            conn.Open();

            Console.WriteLine("Połączono z bazą. Eksportuję metadane...");

            ExportDomains(conn, Path.Combine(outputDirectory, "domains.sql"));
            ExportTables(conn, Path.Combine(outputDirectory, "tables.sql"));
            ExportProcedures(conn, Path.Combine(outputDirectory, "procedures.sql"));

            Console.WriteLine("Eksport zakończony.");
            
        }


        // -------------------------------------------------------------
        // 3. Aktualizacja istniejącej bazy na podstawie skryptów
        // -------------------------------------------------------------
        /// <summary>
        /// Wykonuje skrypty aktualizujące w określonej kolejności
        /// (domeny, tabele, procedury) na istniejącej bazie danych.
        /// </summary>
        public static void UpdateDatabase(string connectionString, string scriptsDirectory)
        {

            if (!Directory.Exists(scriptsDirectory))
                throw new DirectoryNotFoundException($"Brak katalogu skryptów: {scriptsDirectory}");
            string dbPath = ExtractDatabasePath(connectionString);
            using var conn = new FbConnection(connectionString);
            conn.Open();

            Console.WriteLine("Połączono z bazą. Aktualizuję...");

            string[] order = { "domains.sql", "tables.sql", "procedures.sql" };

            foreach (var file in order)
            {
                string full = Path.Combine(scriptsDirectory, file);
                if (!File.Exists(full))
                    continue;

                Console.WriteLine($" -> {file}");

                try
                {
                    RunIsql(full, dbPath);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Błąd w {file}: {ex.Message}");
                }
            }

            Console.WriteLine("Aktualizacja zakończona.");
        }
        private static string ExtractDatabasePath(string connectionString)
        {
            foreach (var part in connectionString.Split(';'))
            {
                if (part.Trim().StartsWith("Database=", StringComparison.OrdinalIgnoreCase))
                {
                    return part.Trim().Substring("Database=".Length);
                }
            }

            throw new ArgumentException("Brak parametru Database= w connection string.");
        }

        // -------------------------------------------------------------
        // Pomocnicze: Wykonanie ISQL
        // -------------------------------------------------------------
        private static void RunIsql(string sqlFile, string dbPath = null)
        {
            string isqlPath = FindIsql();

            if (isqlPath == null)
                throw new FileNotFoundException("Nie znaleziono isql.exe...");

            sqlFile = Path.GetFullPath(sqlFile);
            if (dbPath != null)
                dbPath = Path.GetFullPath(dbPath);

            // --- 2. Usunięcie BOM (niewidzialny \uFEFF może psuć pierwszą linię)
            StripBom(sqlFile);

            var args = dbPath == null
                ? $"-user sysdba -password masterkey -i \"{sqlFile}\""
                : $"\"{dbPath}\" -user sysdba -password masterkey -i \"{sqlFile}\"";

            var p = new Process();
            p.StartInfo.FileName = isqlPath;
            p.StartInfo.Arguments = args;
            p.StartInfo.RedirectStandardError = true;
            p.StartInfo.RedirectStandardOutput = true;
            p.StartInfo.UseShellExecute = false;

            p.Start();
            p.WaitForExit();

            string err = p.StandardError.ReadToEnd().Trim();
            if (!string.IsNullOrEmpty(err))
                Console.WriteLine("ISQL Error: " + err);
            string output = p.StandardOutput.ReadToEnd().Trim();
            if (!string.IsNullOrEmpty(output))
                Console.WriteLine(output);
        }

        //Usuwanie pierwszego znaku z utf8
        private static void StripBom(string file)
        {
            var text = File.ReadAllText(file);

            // Jeśli BOM jest na początku pliku — usuń
            if (text.StartsWith("\uFEFF"))
                text = text.Substring(1); 

            File.WriteAllText(file, text);
        }
        // -------------------------------------------------------------
        // Pomocnicze: Automatyczne wykrywanie isql.exe
        // -------------------------------------------------------------
        private static string FindIsql()
        {
            // 1) Szukam przez PATH
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in path.Split(Path.PathSeparator))
            {
                try
                {
                    string full = Path.Combine(dir, "isql.exe");
                    if (File.Exists(full))
                        return full;
                }
                catch { }
            }

            // 2) Standardowe lokalizacje Firebird
            string[] common = {
                    @"C:\Program Files\Firebird\Firebird_5_0\isql.exe",
                    @"C:\Program Files\Firebird\Firebird_5_0\bin\isql.exe",
                    @"C:\Program Files (x86)\Firebird\Firebird_5_0\isql.exe",
                    @"C:\Program Files (x86)\Firebird\Firebird_5_0\bin\isql.exe",


                    @"C:\Program Files\Firebird\Firebird_4_0\isql.exe",
                    @"C:\Program Files\Firebird\Firebird_4_0\bin\isql.exe"
                };

            foreach (var p in common)
                if (File.Exists(p))
                    return p;

            string[] unixPaths = { "/usr/bin/isql", "/usr/local/bin/isql" };
            foreach (var p in unixPaths)
                if (File.Exists(p))
                    return p;

            return null;
        }

        // -------------------------------------------------------------
        // Eksport domen
        // -------------------------------------------------------------
        private static void ExportDomains(FbConnection conn, string file)
        {
            const string sql = @"
                SELECT TRIM(f.RDB$FIELD_NAME), 
                       f.RDB$CHARACTER_LENGTH,
                       f.RDB$FIELD_LENGTH
                FROM RDB$FIELDS f
                WHERE (f.RDB$SYSTEM_FLAG = 0 OR f.RDB$SYSTEM_FLAG IS NULL)
                  AND f.RDB$FIELD_NAME NOT LIKE 'RDB$%'
                ORDER BY 1";

            using var cmd = new FbCommand(sql, conn);
            using var rd = cmd.ExecuteReader();
            using var wr = new StreamWriter(file);

            while (rd.Read())
            {
                string name = rd.GetString(0);
                int len = !rd.IsDBNull(1) ? rd.GetInt32(1)
                        : rd.IsDBNull(2) ? 50 : rd.GetInt32(2);

                wr.WriteLine($"CREATE DOMAIN {name} AS VARCHAR({len});");
            }
        }


        // -------------------------------------------------------------
        // Eksport tabel
        // -------------------------------------------------------------
        private static void ExportTables(FbConnection conn, string file)
        {
            var tables = new List<string>();

            using (var cmd = new FbCommand(@"
                SELECT TRIM(RDB$RELATION_NAME)
                FROM RDB$RELATIONS
                WHERE RDB$SYSTEM_FLAG = 0
                  AND RDB$VIEW_BLR IS NULL
                ORDER BY 1", conn))
            using (var rd = cmd.ExecuteReader())
            {
                while (rd.Read()) tables.Add(rd.GetString(0));
            }

            using var wr = new StreamWriter(file);

            foreach (var table in tables)
            {
                wr.WriteLine($"CREATE TABLE {table} (");

                using var cmd = new FbCommand(@"
                    SELECT TRIM(rf.RDB$FIELD_NAME), 
                           f.RDB$CHARACTER_LENGTH,
                           f.RDB$FIELD_LENGTH
                    FROM RDB$RELATION_FIELDS rf
                    JOIN RDB$FIELDS f ON f.RDB$FIELD_NAME = rf.RDB$FIELD_SOURCE
                    WHERE rf.RDB$RELATION_NAME = @t
                    ORDER BY rf.RDB$FIELD_POSITION", conn);

                cmd.Parameters.AddWithValue("@t", table);

                using var rd = cmd.ExecuteReader();

                var cols = new List<string>();

                while (rd.Read())
                {
                    string col = rd.GetString(0);
                    int len = !rd.IsDBNull(1) ? rd.GetInt32(1)
                            : rd.IsDBNull(2) ? 50 : rd.GetInt32(2);

                    cols.Add($"  {col} VARCHAR({len})");
                }

                wr.WriteLine(string.Join(",\n", cols));
                wr.WriteLine(");");
                wr.WriteLine();
            }
        }


        // -------------------------------------------------------------
        // Eksport procedur
        // -------------------------------------------------------------
        private static void ExportProcedures(FbConnection conn, string file)
        {
            using var cmd = new FbCommand(@"
                SELECT TRIM(p.RDB$PROCEDURE_NAME),
                       p.RDB$PROCEDURE_SOURCE
                FROM RDB$PROCEDURES p
                WHERE p.RDB$SYSTEM_FLAG = 0
                ORDER BY 1", conn);

            using var rd = cmd.ExecuteReader();
            using var wr = new StreamWriter(file);

            while (rd.Read())
            {
                var name = rd.GetString(0);
                var source = rd.IsDBNull(1) ? "" : rd.GetString(1).Trim();

                string returns = GetProcedureReturns(conn, name);

                wr.WriteLine("SET TERM ^ ;");
                wr.WriteLine($"CREATE OR ALTER PROCEDURE {name}");

                if (!string.IsNullOrEmpty(returns))
                    wr.WriteLine($"RETURNS (\n{returns}\n)");

                wr.WriteLine("AS");
                wr.WriteLine(source + " ^");
                wr.WriteLine("SET TERM ; ^");
                wr.WriteLine();
            }
        }

        private static string GetProcedureReturns(FbConnection conn, string proc)
        {
            using var cmd = new FbCommand(@"
                SELECT TRIM(rf.RDB$PARAMETER_NAME), f.RDB$CHARACTER_LENGTH
                FROM RDB$PROCEDURE_PARAMETERS rf
                JOIN RDB$FIELDS f ON f.RDB$FIELD_NAME = rf.RDB$FIELD_SOURCE
                WHERE rf.RDB$PROCEDURE_NAME = @p
                  AND rf.RDB$PARAMETER_TYPE = 1
                ORDER BY rf.RDB$PARAMETER_NUMBER", conn);

            cmd.Parameters.AddWithValue("@p", proc);

            using var rd = cmd.ExecuteReader();
            var list = new List<string>();

            while (rd.Read())
            {
                string name = rd.GetString(0);
                int len = rd.IsDBNull(1) ? 50 : rd.GetInt32(1);
                list.Add($"  {name} VARCHAR({len})");
            }

            return string.Join(",\n", list);
        }
    }
}
