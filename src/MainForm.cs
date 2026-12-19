using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WTFullUnitNameConverter
{
    internal sealed class MainForm : Form
    {
        private static readonly Color Ink = Color.FromArgb(20, 45, 66);
        private static readonly Color Teal = Color.FromArgb(0, 105, 97);
        private static readonly Color Muted = Color.FromArgb(78, 95, 111);
        private readonly TextBox folder = new TextBox { ReadOnly = true, BackColor = Color.White };
        private readonly ComboBox mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly Button browse = ButtonFor("Browse…"), select = ButtonFor("Select files…"),
            refresh = ButtonFor("Rescan"), convert = ButtonFor("Convert names"), restore = ButtonFor("Restore originals");
        private readonly Label status = LabelFor("", Ink), details = LabelFor("", Muted);
        private readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
        private readonly TabPage filesPage = new TabPage("Files"), previewPage = new TabPage("Preview"),
            issuesPage = new TabPage("Issues");
        private readonly DataGridView files = Grid("File", "Changes", "Latest backup");
        private readonly CheckBox selectAll = new CheckBox {
            Text = "Select all", AutoCheck = false, AutoSize = true, Anchor = AnchorStyles.Right
        };
        private readonly HashSet<string> uncheckedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly DataGridView preview = Grid("File", "Unit ID", "Language", "Current name", "New name");
        private readonly TextBox search = new TextBox();
        private readonly Label range = LabelFor("", Muted);
        private readonly Button previous = ButtonFor("‹"), next = ButtonFor("›");
        private const int PageSize = 100;
        private List<Change> filtered;
        private int offset;
        private readonly TextBox issues = new TextBox { ReadOnly = true, Multiline = true,
            ScrollBars = ScrollBars.Vertical, BackColor = Color.White, Dock = DockStyle.Fill };
        private readonly List<Change> changes = new List<Change>();
        private string[] custom = Array.Empty<string>();
        private Batch current, selected;
        private bool busy, changingAll;

        internal MainForm()
        {
            Text = "War Thunder Full Unit Name Converter";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = new Font("Segoe UI", 10);
            ForeColor = Ink;
            BackColor = Color.FromArgb(245, 248, 250);
            StartPosition = FormStartPosition.CenterScreen;
            AllowDrop = true;
            // Dimension rows from the actual system font to support scaled Windows desktops.
            int h = Font.Height;
            MinimumSize = new Size(35 * h, 27 * h);
            ClientSize = new Size(44 * h, 31 * h);
            var layout = new TableLayoutPanel {
                Dock = DockStyle.Fill, Padding = new Padding(h), ColumnCount = 3, RowCount = 8
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 7 * h));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 8 * h));
            foreach (float height in new[] { 2.7f, 1.4f, 2.2f, 2.3f, 1.9f, 1.7f, 0, 2.8f })
                layout.RowStyles.Add(height == 0 ? new RowStyle(SizeType.Percent, 100)
                    : new RowStyle(SizeType.Absolute, height * h));

            void Place(Control c, int x, int y, int span = 1)
            {
                layout.Controls.Add(c, x, y);
                layout.SetColumnSpan(c, span);
            }
            var title = LabelFor("Full unit names", Ink);
            title.Font = new Font(Font.FontFamily, 17, FontStyle.Bold);
            Place(title, 0, 0, 2);
            Place(refresh, 2, 0);
            refresh.Margin = new Padding(3, h / 4, 3, h / 2);
            Place(LabelFor("War Thunder or lang folder", Muted), 0, 1, 3);
            Place(folder, 0, 2, 2);
            Place(browse, 2, 2);
            mode.Items.AddRange(new object[] { "Automatic detection", "Vanilla  ·  units.csv",
                "IFN1  ·  core, infantry and add-ons", "Custom selection" });
            mode.SelectedIndex = 0;
            Place(mode, 0, 3, 2);
            Place(select, 2, 3);
            folder.Anchor = mode.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            status.Font = new Font(Font.FontFamily, 11, FontStyle.Bold);
            Place(status, 0, 4, 2);
            Place(selectAll, 2, 4);
            Place(details, 0, 5, 3);

            filesPage.Controls.Add(files);
            previewPage.Controls.Add(preview);
            var filter = new TableLayoutPanel { Dock = DockStyle.Top, Height = 2 * h, ColumnCount = 5, RowCount = 1 };
            filter.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 4 * h));
            filter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            filter.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 9 * h));
            filter.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 2 * h));
            filter.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 2 * h));
            search.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            range.TextAlign = ContentAlignment.MiddleRight;
            filter.Controls.Add(LabelFor("Find", Muted));
            filter.Controls.Add(search);
            filter.Controls.Add(range);
            filter.Controls.Add(previous);
            filter.Controls.Add(next);
            previewPage.Controls.Add(filter);
            search.TextChanged += (s, e) => FilterChanges();
            previous.Click += (s, e) => ShowPage(offset - PageSize);
            next.Click += (s, e) => ShowPage(offset + PageSize);
            issuesPage.Controls.Add(issues);
            tabs.TabPages.AddRange(new[] { filesPage, previewPage });
            Place(tabs, 0, 6, 3);
            files.Columns[0].FillWeight = 150;
            files.Columns[1].FillWeight = 55;
            files.Columns.Insert(0, new DataGridViewCheckBoxColumn {
                HeaderText = "Use", AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = 3 * h, Resizable = DataGridViewTriState.False,
                ToolTipText = "Include this file in the preview, conversion and restore"
            });
            files.CurrentCellDirtyStateChanged += (s, e) => {
                if (files.IsCurrentCellDirty && files.CurrentCell is DataGridViewCheckBoxCell)
                    files.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            files.CellValueChanged += (s, e) => {
                if (!busy && !changingAll && e.RowIndex >= 0 && e.ColumnIndex == 0)
                    UpdateChecks();
            };
            selectAll.Click += (s, e) => {
                bool check = selectAll.CheckState != CheckState.Checked;
                changingAll = true;
                try
                {
                    foreach (DataGridViewRow row in files.Rows) row.Cells[0].Value = check;
                }
                finally { changingAll = false; }
                UpdateChecks();
            };
            preview.Columns[2].FillWeight = 65;

            convert.EnabledChanged += (s, e) => {
                convert.BackColor = convert.Enabled ? Teal : Color.FromArgb(223, 231, 234);
                convert.FlatAppearance.BorderColor = convert.BackColor;
            };
            convert.ForeColor = Color.White;
            convert.Font = new Font(Font, FontStyle.Bold);
            convert.Margin = restore.Margin = new Padding(3, h / 2, 3, 3);
            restore.Width = 10 * h;
            restore.Dock = DockStyle.Left;
            Place(restore, 0, 7);
            Place(convert, 1, 7, 2);
            Controls.Add(layout);

            Shown += async (s, e) => await Scan(find: true);
            refresh.Click += async (s, e) => await Scan(find: folder.Text.Length == 0);
            mode.SelectionChangeCommitted += async (s, e) => {
                if ((Mode)mode.SelectedIndex == Mode.Custom && custom.Length == 0) ChooseFiles();
                else await Scan();
            };
            browse.Click += (s, e) => BrowseFolder();
            select.Click += (s, e) => ChooseFiles();
            convert.Click += async (s, e) => await Execute(false);
            restore.Click += async (s, e) => await Execute(true);
            DragEnter += (s, e) => e.Effect = !busy && e.Data.GetDataPresent(DataFormats.FileDrop)
                ? DragDropEffects.Copy : DragDropEffects.None;
            DragDrop += (s, e) => UseFiles((string[])e.Data.GetData(DataFormats.FileDrop));
            FormClosing += (s, e) => { if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
            selectAll.Enabled = convert.Enabled = restore.Enabled = false;
        }

        private static Label LabelFor(string text, Color color) => new Label {
            Text = text, AutoEllipsis = true, ForeColor = color, TextAlign = ContentAlignment.MiddleLeft,
            Dock = DockStyle.Fill
        };

        private static Button ButtonFor(string text) => new Button {
            Text = text, Dock = DockStyle.Fill, BackColor = Color.White, FlatStyle = FlatStyle.Flat,
            FlatAppearance = { BorderColor = Color.FromArgb(190, 202, 211) }
        };

        private static DataGridView Grid(params string[] labels)
        {
            var grid = new DataGridView {
                Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackgroundColor = Color.White,
                AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false, MultiSelect = false, RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Color.FromArgb(231, 236, 240), EnableHeadersVisualStyles = false,
                ColumnHeadersDefaultCellStyle = { BackColor = Color.FromArgb(233, 239, 244), ForeColor = Ink,
                    SelectionBackColor = Color.FromArgb(233, 239, 244), SelectionForeColor = Ink },
                DefaultCellStyle = { SelectionBackColor = Color.FromArgb(214, 242, 238), SelectionForeColor = Ink,
                    Padding = new Padding(4, 0, 4, 0) }
            };
            foreach (string label in labels)
                grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = label, ReadOnly = true,
                    SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.FontChanged += (s, e) => {
                grid.RowTemplate.Height = grid.Font.Height * 3 / 2;
                grid.ColumnHeadersHeight = grid.Font.Height * 2;
            };
            return grid;
        }

        private void FilterChanges()
        {
            string query = search.Text.Trim();
            bool Match(string value) => value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
            filtered = query.Length == 0 ? changes : changes.Where(c =>
                Match(c.Id) || Match(c.File) || Match(c.Language) || Match(c.Before) || Match(c.After)).ToList();
            ShowPage(0);
        }

        private void ShowPage(int start)
        {
            offset = start;
            preview.Rows.Clear();
            foreach (var c in filtered.Skip(start).Take(PageSize))
                preview.Rows.Add(c.File, c.Id, c.Language, c.Before, c.After);
            int end = start + preview.Rows.Count;
            range.Text = end == 0 ? "No matches" : $"{start + 1:N0}–{end:N0} of {filtered.Count:N0}";
            previous.Enabled = start > 0;
            next.Enabled = end < filtered.Count;
        }

        private async void BrowseFolder()
        {
            using (var dialog = new FolderBrowserDialog { SelectedPath = folder.Text,
                Description = "Select War Thunder or its lang folder", ShowNewFolderButton = false })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                await SetFolder(dialog.SelectedPath);
            }
        }

        private Task SetFolder(string path)
        {
            folder.Text = path;
            mode.SelectedIndex = (int)Mode.Auto;
            return Scan();
        }

        private void ChooseFiles()
        {
            using (var dialog = new OpenFileDialog { Filter = "Localization tables (*.csv)|*.csv", Multiselect = true,
                InitialDirectory = folder.Text.Length == 0 ? "" : GameLocator.Lang(folder.Text) })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK) UseFiles(dialog.FileNames);
                else if (custom.Length == 0 && mode.SelectedIndex == (int)Mode.Custom)
                {
                    mode.SelectedIndex = (int)Mode.Auto;
                    refresh.PerformClick();
                }
            }
        }

        private async void UseFiles(string[] paths)
        {
            if (busy || paths == null || paths.Length == 0) return;
            if (paths.Length == 1 && Directory.Exists(paths[0])) { await SetFolder(paths[0]); return; }
            custom = paths;
            mode.SelectedIndex = (int)Mode.Custom;
            await Scan();
        }

        private Selection GetSelection()
        {
            var selection = new Selection { Mode = (Mode)mode.SelectedIndex, Folder = folder.Text };
            if (selection.Mode == Mode.Custom) selection.Paths.AddRange(custom);
            return selection;
        }

        private void SetBusy(bool value)
        {
            busy = value;
            UseWaitCursor = value;
            browse.Enabled = select.Enabled = refresh.Enabled = mode.Enabled = !value;
            files.Enabled = selectAll.Enabled = !value && current?.Files.Count > 0;
            UpdateActions();
        }

        private void UpdateActions()
        {
            convert.Enabled = !busy && selected?.ChangeCount > 0;
            restore.Enabled = !busy && selected != null && selected.Files.Any(f => f.CanRestore);
        }

        private void UpdateChecks()
        {
            foreach (DataGridViewRow row in files.Rows)
            {
                string path = (string)row.Tag;
                if (row.Cells[0].Value is true) uncheckedPaths.Remove(path);
                else uncheckedPaths.Add(path);
            }
            RefreshSelection();
        }

        private async Task Scan(bool find = false)
        {
            SetBusy(true);
            status.Text = "Checking localization files…";
            details.Text = "";
            try
            {
                if (find) folder.Text = await Task.Run(GameLocator.Find) ?? "";
                var selection = GetSelection();
                ShowBatch(await Task.Run(() => selection.Scan(false)));
            }
            catch (Exception ex)
            {
                var failed = new Batch();
                failed.Errors.Add(ex.Message);
                ShowBatch(failed);
            }
            finally { SetBusy(false); }
        }

        private void ShowBatch(Batch batch, string summary = null)
        {
            current = batch;
            files.Rows.Clear();
            foreach (var file in batch.Files)
            {
                string name = Path.GetFileName(file.Path);
                int index = files.Rows.Add(!uncheckedPaths.Contains(file.Path),
                    mode.SelectedIndex == (int)Mode.Custom ? file.Path : name,
                    file.Conversion.Changes.Count.ToString("N0"),
                    Path.GetFileName(file.Backup) ?? "—");
                files.Rows[index].Tag = file.Path;
                files.Rows[index].Cells[1].ToolTipText = file.Path;
                foreach (var change in file.Conversion.Changes) change.File = name;
            }
            if (batch.Errors.Count > 0)
            {
                if (!tabs.TabPages.Contains(issuesPage)) tabs.TabPages.Add(issuesPage);
                issuesPage.Text = $"Issues ({batch.Errors.Count})";
                issues.Lines = batch.Errors.ToArray();
                tabs.SelectedTab = issuesPage;
            }
            else tabs.TabPages.Remove(issuesPage);
            search.Clear();
            RefreshSelection(summary);
        }

        private void RefreshSelection(string summary = null)
        {
            selected = current.Excluding(uncheckedPaths);
            int count = selected.Files.Count;
            selectAll.CheckState = count == 0 ? CheckState.Unchecked
                : count == current.Files.Count ? CheckState.Checked : CheckState.Indeterminate;
            filesPage.Text = $"Files ({count}/{current.Files.Count})";
            changes.Clear();
            foreach (var file in selected.Files) changes.AddRange(file.Conversion.Changes);
            FilterChanges();
            previewPage.Text = $"Preview ({changes.Count:N0})";
            if (tabs.SelectedTab == previewPage && changes.Count == 0) tabs.SelectedTab = filesPage;
            status.ForeColor = current.Errors.Count > 0 ? Color.Maroon : Teal;
            status.Text = summary ?? (current.Files.Count == 0 ? "No compatible files selected"
                : count == 0 ? "No files checked"
                : changes.Count == 0 ? CommandLine.UpToDate(count)
                : $"{changes.Count:N0} name change{(changes.Count == 1 ? "" : "s")} available" +
                    (count == 1 ? "" : $" in {selected.Files.Count(f => f.Conversion.Changes.Count > 0)} of {count} checked files"));
            details.Text = current.Errors.Count > 0 ? "Review the Issues tab. Only successfully scanned files can be updated."
                : count == 0 ? "Check files on the Files tab to preview, convert or restore them."
                : changes.Count > 0 ? "Backups are kept next to each changed file. Review the Preview tab before converting."
                : "Drop CSV files or a game folder here, or rescan after a localization update.";
            UpdateActions();
        }

        private async Task Execute(bool restoring)
        {
            SetBusy(true);
            try
            {
                var batch = selected;
                if (restoring)
                {
                    batch = await Task.Run(() => FileProcessor.PrepareRestore(selected));
                    var risks = batch.Files.Where(f => f.NeedsConfirmation).ToList();
                    string prompt = batch.Files.Count == 1
                        ? $"Restore {Path.GetFileName(batch.Files[0].Path)} from its latest backup?"
                        : $"Restore {batch.Files.Count} checked files from their latest backups?";
                    if (risks.Count > 0)
                    {
                        prompt += "\n\nThe following files may contain newer mods or edits. " +
                            "A safety copy will be saved before replacing each file.\n\n" +
                            string.Join("\n", risks.Take(5).Select(f => Path.GetFileName(f.Path))) +
                            (risks.Count > 5 ? "\n…" : "");
                    }
                    if (batch.Files.Count > 0 && MessageBox.Show(this, prompt, "Restore originals",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                }
                status.Text = restoring ? "Restoring originals…" : "Converting names…";
                details.Text = "";
                var selection = GetSelection();
                await Task.Run(() => FileProcessor.Apply(batch, restoring, true));
                var updated = await Task.Run(() => selection.Scan(false));
                updated.Errors.AddRange(batch.Errors.Except(updated.Errors));
                ShowBatch(updated, CommandLine.Summary(batch, restoring));
            }
            catch (Exception ex) { status.Text = "Rescan required"; details.Text = ex.Message; current = selected = null; }
            finally { SetBusy(false); }
        }
    }
}
