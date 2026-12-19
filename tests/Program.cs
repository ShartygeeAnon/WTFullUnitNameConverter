using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using WTFullUnitNameConverter;

internal static class Program
{
    private const string Header = "<ID|readonly|noverify>;<English>\r\n";
    private const string Thai = "alpha_phase_1_shop;▅ Alpha Jet TH\nalpha_phase_1_1;Alpha\nalpha_phase_1_2;Jet\n";
    private static int checks;

    private static void Check(bool success, string label)
    {
        if (!success) throw new Exception(label);
        checks++;
    }

    private static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);

    private static void Converts(string input, string expected, string name, bool discover = false)
    {
        var result = NameConverter.Analyze(Bytes(Header + input), discover);
        Check(result != null && result.Output.SequenceEqual(Bytes(Header + expected)), name);
        var again = NameConverter.Analyze(result.Output, discover);
        Check(again.Changes.Count == 0 && again.Output.SequenceEqual(result.Output), name + " is idempotent");
    }

    private static void Rules()
    {
        Converts("a_2;class\na_0;details\na_1;model", "a_2;model\na_0;details\na_1;model",
            "Complete shopless triplet in arbitrary order", true);
        Converts("a_2;Y\na;Name\na_1;X\na_0;Z", "a_2;Name\na;Name\na_1;Name\na_0;Z", "Plain with triplet");
        Converts("a;A\na_2;B\nb_1;C\nb;D", "a;A\na_2;A\nb_1;D\nb;D", "Both partial plain fallbacks");
        Converts("a_0;Long\na_1;Short\na;Plain\na_2;Type\na_shop;Full",
                 "a_0;Long\na_1;Full\na;Full\na_2;Full\na_shop;Full", "Shop wins");
        Converts(Thai, "alpha_phase_1_shop;▅ Alpha Jet TH\nalpha_phase_1_1;▅ Alpha Jet TH\nalpha_phase_1_2;▅ Alpha Jet TH\n",
            "Add-on without _0 and with numbered base ID", true);
        Converts("m16_shop;M16\nus_m16_ar_shop;M16\nus_m16_ar_0;\"Rifle,\r\n5.56\"\nus_m16_ar_1;Rifle",
                 "m16_shop;M16\nus_m16_ar_shop;M16\nus_m16_ar_0;\"Rifle,\r\n5.56\"\nus_m16_ar_1;M16",
                 "Partial infantry group and unrelated shop", true);
        Converts("b;P\nb_0;D\nb_1;S\nc_0;D\nc_2;S\na_shop;A\na_1;B",
                 "b;P\nb_0;D\nb_1;S\nc_0;D\nc_2;S\na_shop;A\na_1;A", "Incomplete groups stay intact");
        Converts("id_shop;One\nid_shop;Two\nid_2;X\nid_2;Y\nID_2;Z",
                 "id_shop;One\nid_shop;Two\nid_2;One\nid_2;Y\nID_2;Z", "First duplicate wins, ordinal comparison");
    }

    private static void Csv()
    {
        const string prefix = "\uFEFF<ID|readonly|noverify>;<English>;<Russian>;<Comments>;<max_chars>;;\r\n"
            + "\r\n---- NOTES \"ship\" ----\n;;;;\r\n"
            + "ship_0;\"<color=blue>Line 1\r\nLine 2</color>\";Модель;old;17;;;\"extra\r\nfield\"\n"
            + "\"ship_shop\";\"a; \"\"quoted\"\"\nname\";Самолёт;source;30;aux;\r\n";
        var input = Bytes(prefix + "ship_1;Old;B;target;4;hidden;;tail");
        var result = NameConverter.Analyze(input, true);
        Check(result.Changes.Count == 2, "Only language columns edited");
        Check(result.Output.SequenceEqual(Bytes(prefix + "ship_1;\"a; \"\"quoted\"\"\nname\";Самолёт;target;4;hidden;;tail")),
            "BOM, irregular rows, comments, metadata, extra columns, multiline quotes, and mixed EOLs");
        Check(result.Changes[0].After == "a; \"quoted\"\nname", "Preview displays decoded text");
        Converts("x_shop;\"name\"\nx_1;name", "x_shop;\"name\"\nx_1;name", "Equivalent quoting stays untouched");
        foreach (string invalid in new[] { "", "wrong;header\nx_shop;y\nx_1;b", Header + "a_shop;\"bad\na_1;short",
            Header + "a_shop;\"x\"junk\na_2;Y", Header + "a_shop\na_1;Y", Header + "no_variants;X" })
        {
            bool refused = false;
            try { NameConverter.Analyze(Bytes(invalid), false); }
            catch (InvalidDataException) { refused = true; }
            Check(refused, "Reject malformed or unrelated input");
        }
    }

    private static int Run(int expected, params string[] args)
    {
        int code = CommandLine.Parse(args).Run(out string text);
        Check(code == expected, $"Unexpected exit {code} for {string.Join(" ", args)}. {text}");
        return code;
    }

    private static void Discovery(string folder)
    {
        string lang = Directory.CreateDirectory(Path.Combine(folder, "lang")).FullName;
        void Make(string file, string rows) => File.WriteAllBytes(Path.Combine(lang, file), Bytes(Header + rows));
        Make("IFN1_future.csv", Thai);
        Make("new.csv", "\"alpha_phase_1_2\";Jet\nalpha_phase_1_shop;Other");
        Make("IFN1_more.csv", "ships/x_0;Detail\nships/x_1;Name\nships/x_2;Ship");
        Make("units.csv", Thai);
        Make("IFN1_hud.csv", "dmg_msg/a_0;A\ndmg_msg/a_1;B\ndmg_msg/a_2;C\ndmg_msg/a_3;D");
        Make("IFN1_ammo.csv", "weapons/key;A\nweapons/key_1;B\nweapons/key_2;C");
        Make("IFN1_equipment.csv", "launcher;A\nlauncher_shop;B");
        Make("IFN1_radar.csv", "band;A\nband_0;B\nband_1;C\nband_2;D\nband_3;E");
        Make("IFN1_decor.csv.bak", Thai);
        var selection = new Selection { Folder = folder };
        var scan = selection.Scan(false);
        Check(scan.Files.Count == 3 && scan.ChangeCount == 4 && scan.Errors.Count == 0,
            "Structure detection, ignores unrelated tables, backups, and vanilla when IFN1 present");
        selection.Mode = Mode.Ifn1;
        Check(selection.Scan(false).Files.Count == 2, "IFN1 filter");
        selection.Mode = Mode.Vanilla;
        Check(selection.Scan(false).Files.Single().Path == Path.Combine(lang, "units.csv"), "Vanilla filter");
        string addon = Path.Combine(lang, "IFN1_future.csv");
        Run(0, "--dir", lang, "--auto", "--dry-run", "-silent");
        Check(!Directory.EnumerateFiles(lang, "*.csv.bak").Any(f => !f.EndsWith("decor.csv.bak")), "No dry run writes");
        Run(0, "--dir", folder, "--auto");
        Check(File.ReadAllText(addon).Contains("alpha_phase_1_2;▅ Alpha Jet TH"), "Add-on updated");
        Check(File.ReadAllText(Path.Combine(lang, "new.csv")).Contains("\"alpha_phase_1_2\";Other"), "Groups stay file-local");
        Check(File.ReadAllText(Path.Combine(lang, "units.csv")) == Header + Thai, "Vanilla untouched");
        Check(Directory.GetFiles(lang, "*.csv.bak").Length == 4, "Back up only affected files");
        var restore = FileProcessor.PrepareRestore(new Selection { Folder = folder }.Scan(false));
        Check(restore.Files.Count == 3 && restore.Files.All(f => !f.NeedsConfirmation), "Restore preview includes only changed files");
        Run(0, "--dir", folder, "--auto", "--restore");
        Check(File.ReadAllText(addon) == Header + Thai, "Bulk restore");
        Run(0, Path.Combine(lang, "IFN1_fu?ure*.csv"), addon, "-SILENT");
        Run(1, Path.Combine(lang, "missing*.csv"), "--dry-run");
    }

    private static void CheckedFiles(string folder)
    {
        string a = Path.Combine(folder, "first", "names.csv");
        string b = Path.Combine(folder, "second", "names.csv");
        foreach (string path in new[] { a, b })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Bytes(Header + Thai));
        }
        var selection = new Selection { Mode = Mode.Custom };
        selection.Paths.AddRange(new[] { a, b });
        var scan = selection.Scan(false);
        var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Check(scan.Excluding(excluded).ChangeCount == 4, "All files checked by default");
        excluded.Add(a.ToUpperInvariant());
        var selected = scan.Excluding(excluded);
        Check(selected.Files.Single().Path == b && selected.ChangeCount == 2 && scan.ChangeCount == 4,
            "Filter preview by full path without mutating the scan");
        FileProcessor.Apply(selected, false, false);
        Check(selected.Updated == 1 && File.Exists(b + ".bak") && !File.Exists(a + ".bak")
            && File.ReadAllText(a) == Header + Thai, "Unchecked file gets no edits or backup");
        var rescan = selection.Scan(false);
        Check(rescan.Excluding(excluded).ChangeCount == 0, "Excluded changes stay out of rescanned preview");
        excluded.Add(b);
        Check(rescan.Excluding(excluded).Files.Count == 0, "Clearing all checks selects nothing");
        excluded.Clear();
        FileProcessor.Apply(rescan.Excluding(excluded), false, false);
        excluded.Add(b);
        var restore = FileProcessor.PrepareRestore(selection.Scan(false).Excluding(excluded));
        FileProcessor.Apply(restore, true, false);
        Check(restore.Updated == 1 && File.ReadAllText(a) == Header + Thai && File.ReadAllText(b) != Header + Thai,
            "Restore applies only to checked files");
    }

    private static void Safety(string folder)
    {
        string path = Path.Combine(folder, "example.csv");
        string bak = path + ".bak";
        File.WriteAllBytes(path, Bytes(Header + Thai));
        var selection = new Selection { Mode = Mode.Custom };
        selection.Paths.Add(path);
        selection.Paths.Add(path.ToUpperInvariant());
        var first = selection.Scan(false);
        Check(first.Files.Count == 1, "Deduplicate paths");
        File.AppendAllText(path, "\n");
        FileProcessor.Apply(first, false, false);
        Check(first.Errors.Count == 1 && !File.Exists(bak), "Reject stale preview");
        Run(0, path);
        var original = File.ReadAllBytes(bak);
        Check(original.SequenceEqual(Bytes(Header + Thai + "\n")), "Backup is byte exact");
        var guiRestore = FileProcessor.PrepareRestore(selection.Scan(false));
        File.AppendAllText(bak, "edited;backup");
        FileProcessor.Apply(guiRestore, true, true);
        Check(guiRestore.Errors.Count == 1 && guiRestore.Updated == 0, "Skip stale restore when backup changes");
        File.WriteAllBytes(bak, original);
        var timestamp = File.GetLastWriteTimeUtc(path);
        Run(0, path);
        Check(File.GetLastWriteTimeUtc(path) == timestamp && !File.Exists(bak + ".1"), "No-op second run");
        File.WriteAllBytes(path, Bytes(Header + Thai + "new;value"));
        Check(FileProcessor.PrepareRestore(selection.Scan(false)).Files.Single().NeedsConfirmation, "Warn on changed original");
        Run(1, path, "--restore");
        Check(File.ReadAllText(path).EndsWith("new;value"), "Protect independent changes");
        Run(0, path);
        Check(File.ReadAllBytes(bak).SequenceEqual(original) && File.Exists(bak + ".1"), "Versioned backup");
        Run(0, path, "--restore");
        Check(File.ReadAllText(path) == Header + Thai + "new;value", "Restore latest generation");
        Run(0, path);
        Check(!File.Exists(bak + ".2"), "Reuse matching backup");
        File.WriteAllBytes(path, Bytes("broken"));
        Run(0, "--restore", "--force", path);
        Check(File.ReadAllText(Directory.GetFiles(folder, "*.before-restore-*.bak").Single()) == "broken",
            "Preserve mismatched file on forced restore");
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Run(1, path);
        string invalid = Path.Combine(folder, "invalid.csv");
        File.WriteAllBytes(invalid, Bytes(Header + "a_shop;A\na_1;").Concat(new byte[] { 0xff }).ToArray());
        Run(1, invalid, path);
        Check(!File.Exists(invalid + ".bak") && File.ReadAllText(path).Contains("alpha_phase_1_2;▅ Alpha Jet TH"),
            "Reject invalid UTF-8 but finish independent files");
        Check(Directory.GetFiles(folder, "*.tmp").Length == 0, "No leftover staging files");
    }

    private static int Main()
    {
        string folder = Path.Combine(Path.GetTempPath(), "WT Converter Tests " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            Rules();
            Csv();
            Discovery(folder);
            CheckedFiles(folder);
            Safety(folder);
            Console.WriteLine($"{checks} checks passed.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { Directory.Delete(folder, true); }
    }
}
