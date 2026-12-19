using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WTFullUnitNameConverter
{
    internal enum Mode { Auto, Vanilla, Ifn1, Custom }

    internal static class GameLocator
    {
        internal static string Lang(string folder)
        {
            string full = Path.GetFullPath(folder);
            if (full.Length > Path.GetPathRoot(full).Length)
                full = full.TrimEnd(Path.DirectorySeparatorChar);
            return Path.GetFileName(full).Equals("lang", StringComparison.OrdinalIgnoreCase)
                ? full : Path.Combine(full, "lang");
        }

        private static string ReadSteamPath(string key, string name)
        {
            try { return Registry.GetValue(key, name, null) as string; }
            catch (System.Security.SecurityException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        internal static string Find()
        {
            string exe = AppDomain.CurrentDomain.BaseDirectory;
            string[] nearby = { exe, Path.Combine(exe, ".."), Environment.CurrentDirectory };
            foreach (string folder in nearby)
                if (Directory.Exists(Lang(folder))) return Path.GetFullPath(folder);

            string steam = ReadSteamPath(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath")
                ?? ReadSteamPath(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
            if (string.IsNullOrEmpty(steam)) return null;
            var libraries = new List<string> { steam };
            string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
            {
                foreach (string line in File.ReadLines(vdf))
                {
                    var path = Regex.Match(line, "^\\s*\"(?:path|[0-9]+)\"\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);
                    if (path.Success) libraries.Add(path.Groups[1].Value.Replace(@"\\", @"\"));
                }
            }
            var installs = libraries.Select(lib => Path.Combine(lib, "steamapps", "common", "War Thunder"));
            return installs.FirstOrDefault(folder => Directory.Exists(Lang(folder))) ?? installs.FirstOrDefault(Directory.Exists);
        }
    }

    internal sealed class Selection
    {
        internal Mode Mode;
        internal string Folder;
        internal readonly List<string> Paths = new List<string>();

        internal Batch Scan(bool restore)
        {
            var batch = new Batch();
            var candidates = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            void Add(string path, bool discover)
            {
                path = Path.GetFullPath(path);
                if (!discover || !candidates.ContainsKey(path)) candidates[path] = discover;
            }

            if (Mode == Mode.Custom)
            {
                foreach (string arg in Paths)
                {
                    try
                    {
                        if (arg.IndexOfAny(new[] { '*', '?' }) < 0)
                        {
                            Add(arg, false);
                            continue;
                        }
                        string directory = Path.GetDirectoryName(arg);
                        if (string.IsNullOrEmpty(directory)) directory = Environment.CurrentDirectory;
                        var matches = Directory.GetFiles(directory, Path.GetFileName(arg))
                            .Where(IsCsv).ToArray();
                        if (matches.Length == 0) batch.Errors.Add($"No CSV files matched {arg}");
                        foreach (string path in matches) Add(path, true);
                    }
                    catch (Exception ex) { batch.Report(arg, ex); }
                }
            }
            else
            {
                string folder = Folder ?? GameLocator.Find();
                if (string.IsNullOrWhiteSpace(folder))
                    throw new DirectoryNotFoundException("Choose your War Thunder or lang folder.");
                string lang = GameLocator.Lang(folder);
                if (!Directory.Exists(lang)) throw new DirectoryNotFoundException($"Localization folder missing at {lang}");
                if (Mode == Mode.Vanilla) Add(Path.Combine(lang, "units.csv"), false);
                else
                {
                    foreach (string path in Directory.EnumerateFiles(lang, "*.csv").Where(IsCsv))
                    {
                        if (Mode == Mode.Ifn1 && !IsIfn1(path)) continue;
                        Add(path, !Vanilla(path));
                    }
                }
            }

            foreach (var item in candidates.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var plan = FileProcessor.Inspect(item.Key, item.Value, restore);
                    if (plan != null) batch.Files.Add(plan);
                }
                catch (Exception ex) { batch.Report(item.Key, ex); }
            }
            if (Mode == Mode.Auto && batch.Files.Any(f => IsIfn1(f.Path)))
                batch.Files.RemoveAll(f => Vanilla(f.Path));
            if (batch.Files.Count == 0 && batch.Errors.Count == 0)
                batch.Errors.Add("No compatible unit name tables found. Check the folder or select individual files.");
            return batch;
        }

        private static bool IsCsv(string path) => Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase);
        private static bool IsIfn1(string path) => Path.GetFileName(path).StartsWith("IFN1_", StringComparison.OrdinalIgnoreCase);
        private static bool Vanilla(string path) => Path.GetFileName(path).Equals("units.csv", StringComparison.OrdinalIgnoreCase);
    }
}
