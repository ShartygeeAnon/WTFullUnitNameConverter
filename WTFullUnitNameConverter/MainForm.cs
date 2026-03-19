using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using CsvHelper;
using CsvHelper.Configuration;

namespace WTFullUnitNameConverter
{
    public partial class MainForm : Form
    {
        private readonly string[] arguments = Environment.GetCommandLineArgs();
        private string[] selectedFiles = new string[0];

        public MainForm()
        {
            InitializeComponent();

            openFileDialog1.Multiselect = true;
            openFileDialog1.Title = "Select one or more \"units.csv\" files in the \"lang\" folder in your War Thunder directory";
            openFileDialog1.Filter = "CSV files (*.csv)|*.csv";
        }

        private void button1_Click(object sender, EventArgs e)
        {
            openFileDialog1.FileName = "units.csv";

            if (openFileDialog1.ShowDialog() == DialogResult.OK)
            {
                selectedFiles = openFileDialog1.FileNames;
                textBox1.Lines = selectedFiles;
            }
        }

        private void openFileDialog1_FileOk(object sender, CancelEventArgs e)
        {
            selectedFiles = openFileDialog1.FileNames;
            textBox1.Lines = selectedFiles;
        }

        private void button2_Click(object sender, EventArgs e)
        {
            bool silent = arguments.Any(a => string.Equals(a, "-silent", StringComparison.OrdinalIgnoreCase));
            var files = GetSelectedFiles();

            ProcessFiles(files, silent);
        }

        private void ProcessFiles(IEnumerable<string> files, bool silent)
        {
            var fileList = files
                .Where(f => !string.IsNullOrWhiteSpace(f))
                .Select(f => f.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (fileList.Count == 0)
            {
                if (!silent)
                    MessageBox.Show("No files selected!", "Error!");
                return;
            }

            int totalChanges = 0;
            int processedFiles = 0;
            var failedFiles = new List<string>();

            foreach (var file in fileList)
            {
                if (!IsValidCsvPath(file))
                {
                    failedFiles.Add($"{file} (invalid or missing file)");
                    continue;
                }

                try
                {
                    int changes = ProcessFile(file);
                    totalChanges += changes;
                    processedFiles++;
                }
                catch (IOException)
                {
                    failedFiles.Add($"{file} (file is in use)");
                }
                catch (Exception ex)
                {
                    failedFiles.Add($"{file} ({ex.Message})");
                }
            }

            if (!silent)
            {
                if (processedFiles == 0)
                {
                    MessageBox.Show(
                        "No valid files could be processed.\n\n" + string.Join("\n", failedFiles),
                        "Error!");
                    return;
                }

                string message =
                    $"Processed {processedFiles} file(s).\n" +
                    $"Total text cell changes applied: {totalChanges}.\n" +
                    $"Backups were created next to each modified file as <name>.bak.";

                if (failedFiles.Count > 0)
                {
                    message += "\n\nFailed files:\n" + string.Join("\n", failedFiles);
                }

                MessageBox.Show(message, "Message");
            }
        }

        private string[] GetSelectedFiles()
        {
            var fromTextBox = (textBox1.Lines ?? new string[0])
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToArray();

            if (fromTextBox.Length > 0)
                return fromTextBox;

            return selectedFiles ?? new string[0];
        }

        private bool IsValidCsvPath(string path)
        {
            return !string.IsNullOrWhiteSpace(path)
                   && File.Exists(path)
                   && path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);
        }

        private int ProcessFile(string path)
        {
            // CsvHelper handles quoted multiline fields correctly, so a _0 name may span
            // any number of physical lines as long as it is enclosed in quotes.
            var config = new CsvConfiguration(CultureInfo.InvariantCulture)
            {
                Delimiter = ";",
                BadDataFound = null,
                IgnoreBlankLines = false
            };

            string[] header;
            var rows = new List<Dictionary<string, string>>();

            using (var reader = new StreamReader(path))
            using (var csv = new CsvReader(reader, config))
            {
                if (!csv.Read())
                    throw new InvalidOperationException("CSV appears empty.");

                csv.ReadHeader();
                header = csv.HeaderRecord;

                while (csv.Read())
                {
                    var record = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var h in header)
                    {
                        string val = "";
                        try { val = csv.GetField(h) ?? ""; }
                        catch { val = ""; }
                        record[h] = val;
                    }
                    rows.Add(record);
                }
            }

            if (header == null || header.Length == 0)
                throw new InvalidOperationException("CSV header could not be read.");

            string idCol = header[0];

            // Build groups: base -> (variant -> row index)
            var groups = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);

            for (int i = 0; i < rows.Count; i++)
            {
                var name = rows[i].ContainsKey(idCol) ? rows[i][idCol] ?? "" : "";
                var (baseId, variant) = SplitVariant(name);

                if (!groups.ContainsKey(baseId))
                    groups[baseId] = new Dictionary<string, int>(StringComparer.Ordinal);

                // If duplicate variants appear, keep the first occurrence
                if (!groups[baseId].ContainsKey(variant))
                    groups[baseId][variant] = i;
            }

            int changes = 0;

            // All columns except the ID column are considered textual data
            var copyCols = header.Where(h => !string.Equals(h, idCol, StringComparison.Ordinal)).ToArray();

            void CopyFromTo(int srcIdx, int dstIdx)
            {
                var src = rows[srcIdx];
                var dst = rows[dstIdx];

                foreach (var col in copyCols)
                {
                    var s = src.ContainsKey(col) ? src[col] : "";
                    var d = dst.ContainsKey(col) ? dst[col] : "";

                    if (!string.Equals(s, d, StringComparison.Ordinal))
                    {
                        dst[col] = s;
                        changes++;
                    }
                }
            }

            foreach (var kv in groups)
            {
                var variants = kv.Value;

                bool has0 = variants.ContainsKey("_0");
                bool has1 = variants.ContainsKey("_1");
                bool has2 = variants.ContainsKey("_2");
                bool hasshop = variants.ContainsKey("_shop");
                bool hasplain = variants.ContainsKey("");

                // Case 1: _0, _1, _2 present & no _shop & no plain -> copy _1 -> _2
                if (has0 && has1 && has2 && !hasshop && !hasplain)
                {
                    CopyFromTo(variants["_1"], variants["_2"]);
                    continue;
                }

                // Case 2: plain + _0, _1, _2 present & no _shop -> copy plain -> _1 and _2
                if (hasplain && has0 && has1 && has2 && !hasshop)
                {
                    CopyFromTo(variants[""], variants["_1"]);
                    CopyFromTo(variants[""], variants["_2"]);
                    continue;
                }

                // Case 3: shop present -> shop replaces _1/_2 and plain, leave _0 alone
                if (hasshop)
                {
                    int shopIdx = variants["_shop"];
                    if (has1) CopyFromTo(shopIdx, variants["_1"]);
                    if (has2) CopyFromTo(shopIdx, variants["_2"]);
                    if (hasplain) CopyFromTo(shopIdx, variants[""]);
                    continue;
                }

                // Case 4: fallback: plain exists and _1/_2 exist but no _0 and no _shop
                if (hasplain && !has0 && !hasshop && (has1 || has2))
                {
                    if (has1) CopyFromTo(variants[""], variants["_1"]);
                    if (has2) CopyFromTo(variants[""], variants["_2"]);
                    continue;
                }

                // Other combinations are left untouched
            }

            if (changes > 0)
            {
                string bak = path + ".bak";
                File.Copy(path, bak, true);

                using (var writer = new StreamWriter(path))
                using (var csvWriter = new CsvWriter(writer, config))
                {
                    foreach (var h in header)
                        csvWriter.WriteField(h);
                    csvWriter.NextRecord();

                    foreach (var row in rows)
                    {
                        foreach (var h in header)
                        {
                            string val = row.ContainsKey(h) ? row[h] : "";
                            csvWriter.WriteField(val);
                        }
                        csvWriter.NextRecord();
                    }

                    csvWriter.Flush();
                }
            }

            return changes;
        }

        /// <summary>
        /// Split an id into (base, variant).
        /// Variant is one of: "_0", "_1", "_2", "_shop", or "" for plain.
        /// </summary>
        private (string baseId, string variant) SplitVariant(string id)
        {
            if (string.IsNullOrEmpty(id))
                return (id ?? "", "");

            if (id.EndsWith("_0", StringComparison.Ordinal))
                return (id.Substring(0, id.Length - 2), "_0");
            if (id.EndsWith("_1", StringComparison.Ordinal))
                return (id.Substring(0, id.Length - 2), "_1");
            if (id.EndsWith("_2", StringComparison.Ordinal))
                return (id.Substring(0, id.Length - 2), "_2");
            if (id.EndsWith("_shop", StringComparison.Ordinal))
                return (id.Substring(0, id.Length - 5), "_shop");

            return (id, "");
        }

        public void MainForm_Load(object sender, EventArgs e)
        {
            var cli = ParseCommandLine();
            if (cli.Files.Length == 0)
            {
                if (cli.Silent)
                    Application.Exit();

                return;
            }

            selectedFiles = cli.Files;
            textBox1.Lines = selectedFiles;

            try
            {
                ProcessFiles(selectedFiles, cli.Silent);
            }
            finally
            {
                // Always exit if launched with CLI files
                BeginInvoke(new Action(Application.Exit));
            }
        }

        private (string[] Files, bool Silent) ParseCommandLine()
        {
            var args = arguments.Skip(1);

            bool silent = false;
            var files = new List<string>();

            foreach (var arg in args)
            {
                if (string.Equals(arg, "-silent", StringComparison.OrdinalIgnoreCase))
                {
                    silent = true;
                    continue;
                }

                // Handle wildcard patterns like IFN1_01*.csv
                if (arg.Contains("*") || arg.Contains("?"))
                {
                    string directory = Path.GetDirectoryName(arg);
                    if (string.IsNullOrEmpty(directory))
                        directory = Directory.GetCurrentDirectory();

                    string pattern = Path.GetFileName(arg);

                    try
                    {
                        var matched = Directory.GetFiles(directory, pattern);
                        files.AddRange(matched);
                    }
                    catch
                    {
                        // Ignore invalid patterns silently (or log if you prefer)
                    }
                }
                else
                {
                    files.Add(arg);
                }
            }

            return (files.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), silent);
        }
    }
}
