using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace WTFullUnitNameConverter
{
    internal sealed class FilePlan
    {
        internal string Path;
        internal byte[] Input;
        internal Conversion Conversion;
        internal string Backup;
        internal byte[] Original;
        internal bool CanRestore, NeedsConfirmation, Discovered;
    }

    internal sealed class Batch
    {
        internal readonly List<FilePlan> Files = new List<FilePlan>();
        internal readonly List<string> Errors = new List<string>();
        internal int ChangeCount => Files.Sum(f => f.Conversion.Changes.Count);
        internal int Updated, Backups, AppliedChanges;

        // Keep the original plans and their stale-file checks, but give each
        // operation its own result counters and only the files in the preview.
        internal Batch Excluding(ISet<string> uncheckedPaths)
        {
            var selected = new Batch();
            selected.Files.AddRange(Files.Where(f => !uncheckedPaths.Contains(f.Path)));
            return selected;
        }

        internal void Report(string path, Exception ex)
        {
            string reason = ex is DecoderFallbackException ? "Invalid UTF-8 data." : ex.Message;
            Errors.Add($"{path} — {reason}");
        }
    }

    internal static class FileProcessor
    {
        // Fast filter before strict decoding. Some unrelated game tables use other encodings.
        private static bool MayContainUnits(byte[] bytes)
        {
            bool source = false, target = false;
            for (int i = 0; i + 2 < bytes.Length; i++)
            {
                if (bytes[i] != '_') continue;
                byte next = bytes[i + 1];
                if (next == 's' && i + 5 < bytes.Length && bytes[i + 2] == 'h'
                    && bytes[i + 3] == 'o' && bytes[i + 4] == 'p') source = true;
                if (bytes[i + 2] == ';' || bytes[i + 2] == '"')
                {
                    if (next == '0') source = true;
                    if (next == '1' || next == '2') target = true;
                }
                if (source && target) return true;
            }
            return false;
        }

        internal static FilePlan Inspect(string path, bool discover, bool restore)
        {
            if (!string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Select a .csv file.");
            byte[] input = File.ReadAllBytes(path);
            string backup = LatestBackup(path);
            byte[] original = backup == null ? null : File.ReadAllBytes(backup);
            // Restore can recover a damaged CSV. Identify the table by the backup in this case.
            byte[] inspect = restore && original != null ? original : input;
            if (discover && !MayContainUnits(inspect)) return null;
            var conversion = NameConverter.Analyze(inspect, discover);
            if (conversion == null) return null;
            var plan = new FilePlan {
                Path = path, Input = input, Conversion = conversion, Backup = backup, Original = original,
                Discovered = discover, CanRestore = original != null && !input.SequenceEqual(original)
            };
            if (restore && plan.CanRestore)
                plan.NeedsConfirmation = !conversion.Output.SequenceEqual(input);
            return plan;
        }

        // GUI restores are scoped to the previous preview. Apply checks the
        // selected backup and current file again immediately before writing.
        internal static Batch PrepareRestore(Batch preview)
        {
            var batch = new Batch();
            foreach (var file in preview.Files.Where(f => f.CanRestore))
            {
                try
                {
                    var expected = NameConverter.Analyze(file.Original, file.Discovered);
                    if (expected == null) throw new InvalidDataException("Backup is not a unit table.");
                    file.NeedsConfirmation = !expected.Output.SequenceEqual(file.Input);
                    batch.Files.Add(file);
                }
                catch (Exception ex) { batch.Report(file.Path, ex); }
            }
            return batch;
        }

        private static string LatestBackup(string path)
        {
            string first = path + ".bak";
            string latest = File.Exists(first) ? first : null;
            int highest = 0;
            foreach (string file in Directory.EnumerateFiles(Path.GetDirectoryName(path), Path.GetFileName(first) + ".*"))
            {
                if (file.StartsWith(first + ".", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(file.Substring(first.Length + 1), out int n) && n > highest)
                {
                    latest = file;
                    highest = n;
                }
            }
            return latest;
        }

        private static string NextBackup(FilePlan plan)
        {
            string first = plan.Path + ".bak";
            if (plan.Backup == null) return first;
            int n = plan.Backup == first ? 0 : int.Parse(Path.GetExtension(plan.Backup).Substring(1));
            return first + "." + checked(n + 1);
        }

        internal static void Apply(Batch batch, bool restore, bool force)
        {
            foreach (var plan in batch.Files)
            {
                if (restore ? !plan.CanRestore : plan.Conversion.Changes.Count == 0) continue;
                try
                {
                    if (restore && plan.NeedsConfirmation && !force)
                        throw new IOException("File differs from the expected conversion. Review it before using --restore --force.");
                    byte[] output = restore ? plan.Original : plan.Conversion.Output;
                    if (!restore && NameConverter.Analyze(output, plan.Discovered)?.Changes.Count != 0)
                        throw new InvalidDataException("Conversion validation failed.");

                    // Never write a stale preview or silently roll back another generation.
                    if (LatestBackup(plan.Path) != plan.Backup ||
                        (plan.Backup != null && !File.ReadAllBytes(plan.Backup).SequenceEqual(plan.Original)))
                        throw new IOException("Backup changed after preview. Scan again.");

                    string save = null;
                    if (restore && plan.NeedsConfirmation)
                        save = plan.Path + ".before-restore-" + Guid.NewGuid().ToString("N") + ".bak";
                    else if (!restore && (plan.CanRestore || plan.Backup == null))
                        save = NextBackup(plan);

                    Replace(plan.Path, plan.Input, output, save);
                    batch.Updated++;
                    if (!restore) batch.AppliedChanges += plan.Conversion.Changes.Count;
                    if (save != null) batch.Backups++;
                }
                catch (Exception ex) { batch.Report(plan.Path, ex); }
            }
        }

        private static void Replace(string path, byte[] input, byte[] output, string backup)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(output, 0, output.Length);
                    stream.Flush(true);
                }
                if (!File.ReadAllBytes(temp).SequenceEqual(output))
                    throw new IOException("Temporary file failed verification.");
                if (!File.ReadAllBytes(path).SequenceEqual(input))
                    throw new IOException("File changed after preview. Scan again.");
                if (backup != null)
                {
                    File.Copy(path, backup, false);
                    if (!File.ReadAllBytes(backup).SequenceEqual(input))
                        throw new IOException("Backup failed verification.");
                }
                // Both paths are in the same directory. Fail safely on unsupported volumes.
                File.Replace(temp, path, null);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }
}
