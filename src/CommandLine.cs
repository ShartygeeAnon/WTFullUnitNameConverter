using System;
using System.IO;
using System.Linq;
using System.Text;

namespace WTFullUnitNameConverter
{
    internal sealed class CommandLine
    {
        internal readonly Selection Selection = new Selection();
        internal bool Restore, Force, DryRun, Help;

        internal const string Usage = @"WTFullUnitNameConverter [--auto | --vanilla | --ifn1] [--dir FOLDER]
WTFullUnitNameConverter FILE [FILE ...]     (wildcards supported)

No arguments     Open the converter window
--auto           Detect compatible localization tables (default)
--vanilla        Use lang\units.csv
--ifn1           Scan IFN1 tables, including infantry and add-ons
--dir FOLDER     War Thunder or lang directory
--dry-run        Preview without writing
--restore        Restore the latest backups
--force          Allow a mismatched restore and keep a safety copy
--silent         Suppress dialogs (-silent also works)
--help           Show this help";

        internal static CommandLine Parse(string[] args)
        {
            var cmd = new CommandLine();
            Mode? mode = null;
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                switch (arg.ToLowerInvariant())
                {
                    case "--help": case "-h": case "/?": cmd.Help = true; break;
                    case "--silent": case "-silent": break; // Handled before parsing, including usage errors.
                    case "--restore": cmd.Restore = true; break;
                    case "--force": cmd.Force = true; break;
                    case "--dry-run": cmd.DryRun = true; break;
                    case "--dir":
                        if (++i == args.Length || string.IsNullOrWhiteSpace(args[i]) || args[i].StartsWith("-"))
                            throw new ArgumentException("Supply a War Thunder or lang folder after --dir.");
                        cmd.Selection.Folder = Path.GetFullPath(args[i]);
                        break;
                    case "--auto": case "--ifn1": case "--vanilla":
                        if (mode.HasValue) throw new ArgumentException("Choose only one scan mode.");
                        mode = (Mode)Enum.Parse(typeof(Mode), arg.Substring(2), true);
                        break;
                    default:
                        if (arg.StartsWith("-") || string.IsNullOrWhiteSpace(arg))
                            throw new ArgumentException($"Unknown argument '{arg}'. Use --help for options.");
                        cmd.Selection.Paths.Add(arg);
                        break;
                }
            }
            if (cmd.Selection.Paths.Count > 0)
            {
                if (mode.HasValue || cmd.Selection.Folder != null)
                    throw new ArgumentException("Supply either CSV paths or a folder and scan mode.");
                cmd.Selection.Mode = Mode.Custom;
            }
            else cmd.Selection.Mode = mode ?? Mode.Auto;
            if (cmd.Force && !cmd.Restore) throw new ArgumentException("--force is only valid with --restore.");
            if (!cmd.Help && !mode.HasValue && cmd.Selection.Folder == null && cmd.Selection.Paths.Count == 0
                && !cmd.Restore && !cmd.DryRun)
                throw new ArgumentException("Specify --auto or a CSV path to convert in silent mode.");
            return cmd;
        }

        internal int Run(out string message)
        {
            if (Help) { message = Usage; return 0; }
            Batch batch = Selection.Scan(Restore);
            var report = new StringBuilder();
            if (Restore && batch.Files.Count > 0 && batch.Files.All(f => f.Backup == null))
                batch.Errors.Add("No backups found.");
            if (DryRun)
            {
                foreach (var file in batch.Files)
                {
                    string state = !Restore ? Count(file.Conversion.Changes.Count, "change")
                        : file.Backup == null ? "no backup" : !file.CanRestore ? "already original"
                        : file.NeedsConfirmation ? "mismatch, requires --force" : "ready to restore";
                    report.AppendLine($"{Path.GetFileName(file.Path)}   {state}");
                }
                report.Append(Restore
                    ? $"Preview only. {batch.Files.Count(f => f.CanRestore)} of {batch.Files.Count} files differ from backups."
                    : $"Preview only. {Count(batch.ChangeCount, "change")} across {Count(batch.Files.Count, "file")}.");
            }
            else
            {
                FileProcessor.Apply(batch, Restore, Force);
                report.Append(Summary(batch, Restore));
            }
            if (batch.Errors.Count > 0)
                report.AppendLine().AppendLine().Append(string.Join(Environment.NewLine, batch.Errors));
            message = report.ToString();
            return batch.Errors.Count == 0 ? 0 : 1;
        }

        private static string Count(int n, string noun) => $"{n:N0} {noun}{(n == 1 ? "" : "s")}";

        internal static string UpToDate(int n) =>
            n == 1 ? "The file is up to date." : $"All {n} files are up to date.";

        internal static string Summary(Batch batch, bool restore)
        {
            if (batch.Errors.Count == 0 && batch.Updated == 0)
                return restore ? "All available backups already match." : UpToDate(batch.Files.Count);
            if (restore)
                return $"{Count(batch.Updated, "file")} restored." + (batch.Backups == 0 ? ""
                    : batch.Backups == 1 ? " 1 safety copy saved." : $" {batch.Backups} safety copies saved.");
            return $"{Count(batch.Updated, "file")} updated. {Count(batch.AppliedChanges, "name")} changed. " +
                $"{Count(batch.Backups, "backup")} created.";
        }
    }
}
