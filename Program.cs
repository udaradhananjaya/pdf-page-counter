using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new CounterForm());
    }
}

internal sealed class CounterForm : AppWindow
{
    private const string NotCounted = "—";
    private const string DefaultCopyType = "Use defaults";
    private const string HardCopyType = "Hard copy";
    private const string SoftCopyType = "Soft copy";
    private const string BothCopyTypes = "Both";
    private static readonly string[] CopyChoices = { DefaultCopyType, HardCopyType, SoftCopyType, BothCopyTypes };
    private readonly DataGridViewTextBoxColumn copyType = new DataGridViewTextBoxColumn {
        HeaderText = "Copy type", Width = 150, ReadOnly = true
    };
    private Button bulkCopyType;
    private readonly DataGridView files = new DataGridView();
    private readonly CheckBox hard = AppTheme.CopyOption("Hard copies", true);
    private readonly CheckBox soft = AppTheme.CopyOption("Soft copies", false);
    private const decimal DefaultHardFirst = 500;
    private const decimal DefaultHardExtra = 200;
    private const decimal DefaultSoftFirst = 300;
    private const decimal DefaultSoftExtra = 100;
    private readonly NumericUpDown hardFirst = AppTheme.Rate(AppOptions.ReadRate(AppOptions.HardFirstRate, DefaultHardFirst));
    private readonly NumericUpDown hardExtra = AppTheme.Rate(AppOptions.ReadRate(AppOptions.HardExtraRate, DefaultHardExtra));
    private readonly NumericUpDown softFirst = AppTheme.Rate(AppOptions.ReadRate(AppOptions.SoftFirstRate, DefaultSoftFirst));
    private readonly NumericUpDown softExtra = AppTheme.Rate(AppOptions.ReadRate(AppOptions.SoftExtraRate, DefaultSoftExtra));
    private readonly Label status = new Label { AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label total = new Label { AutoSize = true, Text = NotCounted, ForeColor = AppTheme.Accent, Font = new Font("Segoe UI", 20, FontStyle.Bold) };
    private readonly Label subtotals = Caption("");
    private readonly TableLayoutPanel layout = new TableLayoutPanel();
    private readonly HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> folderFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private Button count;
    private Button print;
    private Button forceStop;
    private bool showPrintForSoft = AppOptions.ShowPrintForSoft;
    private string preferredPrinter = AppOptions.PreferredPrinter;
    private CancellationTokenSource printCancellation;
    private Task<bool> earlyQueueCleanup;
    private string printBatch;
    private string printerName;
    private bool busy;
    private bool ratesChanged;
    private Task<Uri> availableUpdate = Task.FromResult<Uri>(null);

    internal CounterForm() : this(ReleaseUpdates.CheckAsync, ReleaseUpdates.OpenDownload)
    {
    }

    internal CounterForm(Func<Version, Task<Uri>> checkForUpdate, Action<Uri> openDownload)
    {
        Text = "PDF Page Counter";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(790, 610);
        MinimumSize = new Size(660, 500);

        layout.Dock = DockStyle.Fill;
        layout.Padding = new Padding(22, 16, 22, 14);
        layout.ColumnCount = 1;
        layout.RowCount = 6;
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < layout.RowCount; row++)
            layout.RowStyles.Add(row == 2 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);

        var header = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 12) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(new Label {
            Text = Text, AutoSize = true, Font = new Font("Segoe UI", 22, FontStyle.Bold), ForeColor = AppTheme.Accent,
            Margin = new Padding(0), Anchor = AnchorStyles.Left
        }, 0, 0);
        var about = AppTheme.Button("About");
        about.Click += (sender, args) => AppDialog.ShowAbout(this, availableUpdate, openDownload);
        Shown += async (sender, args) =>
        {
            availableUpdate = checkForUpdate(typeof(CounterForm).Assembly.GetName().Version);
            Uri update = await availableUpdate;
            if (update != null && !about.IsDisposed)
            {
                about.UpdateAvailable = true;
                about.AccessibleDescription = "A new version is available";
                about.Invalidate();
            }
        };
        about.Margin = new Padding(0);
        about.Anchor = AnchorStyles.Right;
        var headerActions = Bar(ButtonFor("Options", ShowOptions), about);
        headerActions.Anchor = AnchorStyles.Right;
        header.Controls.Add(headerActions, 1, 0);
        layout.Controls.Add(header, 0, 0);
        bulkCopyType = ButtonFor("Set copy type  ▾", (sender, args) =>
            ShowCopyTypeMenu(bulkCopyType, new Point(0, bulkCopyType.Height), files.SelectedRows.Cast<DataGridViewRow>().ToArray()));
        bulkCopyType.Enabled = false;
        bulkCopyType.AccessibleName = "Set copy type for selected files";
        layout.Controls.Add(Bar(ButtonFor("Add Files…", SelectFiles), ButtonFor("Add Folders…", SelectFolders),
            ButtonFor("Remove Selected", RemoveSelected), bulkCopyType), 0, 1);

        files.Dock = DockStyle.Fill;
        files.Margin = new Padding(0, 8, 0, 12);
        files.BackgroundColor = AppTheme.Surface;
        files.BorderStyle = BorderStyle.FixedSingle;
        files.GridColor = AppTheme.Border;
        files.EnableHeadersVisualStyles = false;
        files.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        files.ColumnHeadersDefaultCellStyle.BackColor = AppTheme.Raised;
        files.ColumnHeadersDefaultCellStyle.ForeColor = AppTheme.Text;
        files.ColumnHeadersDefaultCellStyle.SelectionBackColor = AppTheme.Raised;
        files.ColumnHeadersDefaultCellStyle.SelectionForeColor = AppTheme.Text;
        files.DefaultCellStyle.BackColor = AppTheme.Surface;
        files.DefaultCellStyle.ForeColor = AppTheme.Text;
        files.DefaultCellStyle.SelectionBackColor = AppTheme.Selection;
        files.DefaultCellStyle.SelectionForeColor = AppTheme.Text;
        files.AlternatingRowsDefaultCellStyle.BackColor = AppTheme.Background;
        files.RowHeadersVisible = false;
        files.AllowUserToAddRows = false;
        files.AllowUserToDeleteRows = false;
        files.AllowUserToResizeRows = false;
        files.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        files.RowTemplate.Height = 31;
        files.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "File", ReadOnly = true, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        files.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Pages", ReadOnly = true, Width = 65 });
        files.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Charge (Rs.)", ReadOnly = true, Width = 114 });
        files.Columns.Add(copyType);
        copyType.DisplayIndex = 2;
        files.CellPainting += PaintCopyTypeCell;
        files.CellMouseClick += (sender, args) =>
        {
            if (args.Button == MouseButtons.Left && args.ColumnIndex == copyType.Index && args.RowIndex >= 0)
                ShowRowCopyTypeMenu(args.RowIndex);
        };
        files.KeyDown += (sender, args) =>
        {
            if (files.CurrentCell != null && files.CurrentCell.ColumnIndex == copyType.Index &&
                (args.KeyCode == Keys.Space || args.KeyCode == Keys.F4))
            {
                args.SuppressKeyPress = true;
                ShowRowCopyTypeMenu(files.CurrentCell.RowIndex);
            }
        };
        files.SelectionChanged += (sender, args) => bulkCopyType.Enabled = !busy && files.SelectedRows.Count > 0;
        foreach (DataGridViewColumn column in files.Columns)
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
        files.Columns[1].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        files.Columns[2].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        layout.Controls.Add(files, 0, 2);

        var rates = new TableLayoutPanel {
            AutoSize = true, Dock = DockStyle.Top, ColumnCount = 3, RowCount = 3,
            BackColor = AppTheme.Surface, Padding = new Padding(12, 8, 12, 8), Margin = new Padding(0)
        };
        rates.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rates.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        rates.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        rates.Controls.Add(Caption("Default copy types & rates (Rs.)"), 0, 0);
        rates.Controls.Add(Caption("First page"), 1, 0);
        rates.Controls.Add(Caption("Additional page"), 2, 0);
        rates.Controls.Add(hard, 0, 1);
        rates.Controls.Add(hardFirst, 1, 1);
        rates.Controls.Add(hardExtra, 2, 1);
        rates.Controls.Add(soft, 0, 2);
        rates.Controls.Add(softFirst, 1, 2);
        rates.Controls.Add(softExtra, 2, 2);
        hardFirst.AccessibleName = "Hard copies first page rate";
        hardExtra.AccessibleName = "Hard copies additional page rate";
        softFirst.AccessibleName = "Soft copies first page rate";
        softExtra.AccessibleName = "Soft copies additional page rate";
        layout.Controls.Add(rates, 0, 3);

        var summary = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Top, Margin = new Padding(0, 10, 0, 8) };
        summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        summary.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        status.ForeColor = AppTheme.Muted;
        summary.Controls.Add(status, 0, 0);
        var totalBar = Bar(Caption("Grand total"), total);
        totalBar.Anchor = AnchorStyles.Right;
        totalBar.Controls[0].Margin = new Padding(0, 11, 8, 0);
        var totalsPanel = Bar(subtotals, totalBar);
        totalsPanel.FlowDirection = FlowDirection.TopDown;
        totalsPanel.Anchor = AnchorStyles.Right;
        summary.Controls.Add(totalsPanel, 1, 0);
        layout.Controls.Add(summary, 0, 4);

        count = ButtonFor("Count", CountFiles, true);
        print = ButtonFor("Print All", PrintFiles);
        forceStop = ButtonFor("Force Stop", StopPrinting, true);
        forceStop.Visible = false;
        var actions = Bar(count, ButtonFor("Reset", Reset), print, forceStop);
        layout.Controls.Add(actions, 0, 5);
        foreach (Control control in new Control[] { this, layout, files })
        {
            control.AllowDrop = true;
            control.DragEnter += FileDragOver;
            control.DragOver += FileDragOver;
            control.DragDrop += FilesDropped;
        }
        AcceptButton = count;
        hard.CheckedChanged += PricingChanged;
        soft.CheckedChanged += PricingChanged;
        foreach (var rate in new[] { hardFirst, hardExtra, softFirst, softExtra })
            rate.ValueChanged += (sender, args) =>
            {
                ratesChanged = true;
                PricingChanged(sender, args);
            };
        FormClosing += SaveRatesOnClose;
        PricingChanged(this, EventArgs.Empty);
    }

    private static Label Caption(string text)
    {
        return new Label { Text = text, AutoSize = true, ForeColor = AppTheme.Muted, Margin = new Padding(3, 3, 3, 4) };
    }

    private static Button ButtonFor(string text, EventHandler handler, bool primary = false)
    {
        var button = AppTheme.Button(text, primary);
        button.Click += handler;
        return button;
    }

    private static FlowLayoutPanel Bar(params Control[] controls)
    {
        var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        bar.Controls.AddRange(controls);
        return bar;
    }

    private void SelectFiles(object sender, EventArgs args)
    {
        using (var dialog = new OpenFileDialog { Filter = DocumentWork.FileFilter, Multiselect = true, RestoreDirectory = true })
            if (dialog.ShowDialog(this) == DialogResult.OK)
                AddFiles(dialog.FileNames);
    }

    private void SelectFolders(object sender, EventArgs args)
    {
        string[] selected;
        try
        {
            selected = FolderPicker.Select(Handle);
        }
        catch (COMException error)
        {
            AppDialog.ShowNotice(this, "Unable to open folder picker", error.Message);
            return;
        }
        if (selected.Length > 0)
            AddLocations(selected);
    }

    private void FileDragOver(object sender, DragEventArgs args)
    {
        args.Effect = !busy && args.Data.GetDataPresent(DataFormats.FileDrop) &&
            (args.AllowedEffect & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void FilesDropped(object sender, DragEventArgs args)
    {
        var dropped = args.Data.GetData(DataFormats.FileDrop) as string[];
        if (!busy && dropped != null)
            AddLocations(dropped);
    }

    private void AddLocations(IEnumerable<string> locations)
    {
        var supportedFiles = new List<string>();
        var errors = new List<string>();
        foreach (string location in locations)
        {
            try
            {
                if (Directory.Exists(location))
                {
                    var contents = Directory.GetFiles(Path.GetFullPath(location)).Where(DocumentWork.IsSupported)
                        .OrderBy(path => path, StringComparer.CurrentCultureIgnoreCase).ToArray();
                    folderFiles.UnionWith(contents);
                    supportedFiles.AddRange(contents);
                }
                else if (DocumentWork.IsSupported(location) && File.Exists(location))
                    supportedFiles.Add(location);
            }
            catch (Exception error)
            {
                errors.Add(location + ": " + error.Message);
            }
        }

        if (supportedFiles.Count > 0)
            AddFiles(supportedFiles);
        if (errors.Count > 0)
            AppDialog.ShowNotice(this, "Unable to read some locations", string.Join(Environment.NewLine, errors));
        else if (supportedFiles.Count == 0)
            status.Text = "No supported PDFs or images found.";
    }

    private void ShowOptions(object sender, EventArgs args)
    {
        string newPrinter = preferredPrinter;
        bool newValue = AppDialog.ShowOptions(this, showPrintForSoft, ref newPrinter);
        if (newValue == showPrintForSoft && string.Equals(newPrinter, preferredPrinter, StringComparison.OrdinalIgnoreCase))
            return;
        showPrintForSoft = newValue;
        preferredPrinter = newPrinter;
        UpdatePrintButton();
        if (!AppOptions.Save(newValue, newPrinter))
            AppDialog.ShowNotice(this, "Options not saved", "The options apply until you close the app, but could not be saved for next time.");
    }

    private void AddFiles(IEnumerable<string> selected)
    {
        foreach (string path in selected)
        {
            if (!DocumentWork.IsSupported(path) || !paths.Add(path))
                continue;
            var row = files.Rows[files.Rows.Add(Path.GetFileName(path), NotCounted, NotCounted, DefaultCopyType)];
            row.Tag = path;
            row.Cells[0].ToolTipText = path;
        }
        files.ClearSelection();
        PricingChanged(this, EventArgs.Empty);
    }

    private void RemoveSelected(object sender, EventArgs args)
    {
        foreach (var row in files.SelectedRows.Cast<DataGridViewRow>().ToArray())
        {
            paths.Remove((string)row.Tag);
            folderFiles.Remove((string)row.Tag);
            files.Rows.Remove(row);
        }
        PricingChanged(this, EventArgs.Empty);
    }

    private void Reset(object sender, EventArgs args)
    {
        files.Rows.Clear();
        paths.Clear();
        folderFiles.Clear();
        hard.Checked = true;
        soft.Checked = false;
        hardFirst.Value = DefaultHardFirst;
        hardExtra.Value = DefaultHardExtra;
        softFirst.Value = DefaultSoftFirst;
        softExtra.Value = DefaultSoftExtra;
        PricingChanged(this, EventArgs.Empty);
    }

    private void SaveRatesOnClose(object sender, FormClosingEventArgs args)
    {
        if (busy)
        {
            args.Cancel = true;
            return;
        }

        // Reading Value also commits an edit that is still in the rate field.
        decimal hardFirstValue = hardFirst.Value;
        decimal hardExtraValue = hardExtra.Value;
        decimal softFirstValue = softFirst.Value;
        decimal softExtraValue = softExtra.Value;
        if (ratesChanged && !AppOptions.SaveRates(hardFirstValue, hardExtraValue, softFirstValue, softExtraValue)
            && args.CloseReason == CloseReason.UserClosing)
            AppDialog.ShowNotice(this, "Rates not saved", "The app couldn't save your rates for next time.");
    }

    private void PricingChanged(object sender, EventArgs args)
    {
        hardFirst.Enabled = hardExtra.Enabled = hard.Checked || FileRows().Any(IncludesHardCopy);
        softFirst.Enabled = softExtra.Enabled = soft.Checked || FileRows().Any(IncludesSoftCopy);
        ClearResults();
    }

    private void PaintCopyTypeCell(object sender, DataGridViewCellPaintingEventArgs args)
    {
        if (args.RowIndex < 0 || args.ColumnIndex != copyType.Index)
            return;

        args.PaintBackground(args.ClipBounds, true);
        Rectangle field = Rectangle.Inflate(args.CellBounds, -3, -3);
        using (var fill = new SolidBrush(AppTheme.Raised))
        using (var border = new Pen(AppTheme.Muted))
        using (var arrow = new SolidBrush(AppTheme.Accent))
        {
            args.Graphics.FillRectangle(fill, field);
            args.Graphics.DrawRectangle(border, field);
            int x = field.Right - 12;
            int y = field.Top + field.Height / 2;
            args.Graphics.FillPolygon(arrow, new[] { new Point(x - 4, y - 2), new Point(x + 4, y - 2), new Point(x, y + 3) });
        }
        var label = new Rectangle(field.Left + 6, field.Top, field.Width - 24, field.Height);
        TextRenderer.DrawText(args.Graphics, (string)args.FormattedValue, args.CellStyle.Font, label, AppTheme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        args.Paint(args.ClipBounds, DataGridViewPaintParts.Focus | DataGridViewPaintParts.Border);
        args.Handled = true;
    }

    private void ShowRowCopyTypeMenu(int rowIndex)
    {
        Rectangle cell = files.GetCellDisplayRectangle(copyType.Index, rowIndex, true);
        ShowCopyTypeMenu(files, new Point(cell.Left, cell.Bottom), new[] { files.Rows[rowIndex] });
    }

    private void ShowCopyTypeMenu(Control anchor, Point location, DataGridViewRow[] rows)
    {
        if (busy || rows.Length == 0)
            return;

        var menu = AppTheme.ChoiceMenu();
        foreach (string choice in CopyChoices)
        {
            var item = new ToolStripMenuItem(choice) { ForeColor = AppTheme.Text };
            item.Checked = rows.All(row => CopyTypeFor(row) == choice);
            item.Click += (sender, args) =>
            {
                foreach (DataGridViewRow row in rows)
                    row.Cells[copyType.Index].Value = choice;
                PricingChanged(this, EventArgs.Empty);
            };
            menu.Items.Add(item);
        }
        // WinForms can close a menu before it dispatches the selected item's click.
        menu.Closed += (sender, args) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(anchor, location);
    }

    private IEnumerable<DataGridViewRow> FileRows()
    {
        return files.Rows.Cast<DataGridViewRow>();
    }

    private string CopyTypeFor(DataGridViewRow row)
    {
        return (string)row.Cells[copyType.Index].Value;
    }

    private bool IncludesHardCopy(DataGridViewRow row)
    {
        string type = CopyTypeFor(row);
        return type == HardCopyType || type == BothCopyTypes || (type == DefaultCopyType && hard.Checked);
    }

    private bool IncludesSoftCopy(DataGridViewRow row)
    {
        string type = CopyTypeFor(row);
        return type == SoftCopyType || type == BothCopyTypes || (type == DefaultCopyType && soft.Checked);
    }

    private bool CanCount()
    {
        return !busy && FileRows().Any(row => IncludesHardCopy(row) || IncludesSoftCopy(row));
    }

    private string[] PrintableFiles()
    {
        // The existing soft-only printing option is only for a batch using the global defaults.
        bool allowSoftBatch = !hard.Checked && soft.Checked && showPrintForSoft &&
            FileRows().All(row => CopyTypeFor(row) == DefaultCopyType);
        return FileRows().Where(row => allowSoftBatch || IncludesHardCopy(row))
            .Select(row => (string)row.Tag).ToArray();
    }

    private void ClearResults()
    {
        foreach (DataGridViewRow row in files.Rows)
        {
            row.Cells[1].Value = NotCounted;
            row.Cells[1].ToolTipText = "";
            row.Cells[2].Value = NotCounted;
        }
        total.Text = NotCounted;
        subtotals.Text = "";
        status.Text = paths.Count == 0 ? "Add or drop PDFs, images, or folders here." : string.Format("{0:N0} file(s) selected", paths.Count);
        count.Enabled = CanCount();
        UpdatePrintButton();
    }

    private void UpdatePrintButton()
    {
        int printable = PrintableFiles().Length;
        print.Visible = printCancellation == null && (printable > 0 ||
            (paths.Count == 0 && (hard.Checked || (soft.Checked && showPrintForSoft))));
        print.Enabled = !busy && printable > 0;
        print.Text = printable == 0 ? "Print All" : string.Format("Print {0:N0} {1}", printable, printable == 1 ? "file" : "files");
    }

    private void SetBusy(bool value)
    {
        busy = value;
        foreach (Control control in layout.Controls)
            if (control != forceStop.Parent)
                control.Enabled = !value;
        foreach (Control control in forceStop.Parent.Controls)
            control.Enabled = !value;
        count.Enabled = CanCount();
        bulkCopyType.Enabled = !busy && files.SelectedRows.Count > 0;
        UpdatePrintButton();
        forceStop.Visible = printCancellation != null;
        forceStop.Enabled = printCancellation != null && !printCancellation.IsCancellationRequested;
    }

    private async void CountFiles(object sender, EventArgs args)
    {
        ClearResults();
        decimal hardFirstRate = hardFirst.Value;
        decimal hardExtraRate = hardExtra.Value;
        decimal softFirstRate = softFirst.Value;
        decimal softExtraRate = softExtra.Value;
        long pages = 0;
        decimal hardSum = 0;
        decimal softSum = 0;
        int failures = 0;
        SetBusy(true);
        try
        {
            foreach (DataGridViewRow row in files.Rows)
            {
                string path = (string)row.Tag;
                status.Text = "Counting " + Path.GetFileName(path) + "…";
                try
                {
                    uint pageCount = await DocumentWork.CountAsync(path);
                    decimal hardCharge = IncludesHardCopy(row) ? DocumentWork.Charge(pageCount, hardFirstRate, hardExtraRate) : 0;
                    decimal softCharge = IncludesSoftCopy(row) ? DocumentWork.Charge(pageCount, softFirstRate, softExtraRate) : 0;
                    pages += pageCount;
                    hardSum += hardCharge;
                    softSum += softCharge;
                    row.Cells[1].Value = pageCount.ToString("N0");
                    row.Cells[2].Value = (hardCharge + softCharge).ToString("N2");
                }
                catch (Exception error)
                {
                    failures++;
                    row.Cells[1].Value = "Error";
                    row.Cells[1].ToolTipText = error.Message;
                }
            }
            status.Text = string.Format("{0:N0} page(s) across {1:N0} file(s)", pages, paths.Count - failures);
            if (failures > 0)
                status.Text += string.Format(" · {0:N0} failed", failures);
            if (failures < paths.Count)
            {
                subtotals.Text = string.Format("Hard copies: Rs. {0:N2}   ·   Soft copies: Rs. {1:N2}", hardSum, softSum);
                total.Text = (failures == 0 ? "Rs. " : "Partial: Rs. ") + (hardSum + softSum).ToString("N2");
            }
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void PrintFiles(object sender, EventArgs args)
    {
        var settings = new PrinterSettings();
        if (!string.IsNullOrEmpty(preferredPrinter))
            settings.PrinterName = preferredPrinter;
        if (!settings.IsValid)
        {
            AppDialog.ShowNotice(this, "Printer unavailable", string.IsNullOrEmpty(preferredPrinter)
                ? "Windows does not have an available default printer. Select a printer in Options."
                : preferredPrinter + " is unavailable. Select another printer in Options.");
            return;
        }

        string selectedPrinter = settings.PrinterName;
        settings.PrinterName = selectedPrinter;
        settings.Copies = 1;
        await PrintBatchAsync(settings);
    }

    private async Task PrintBatchAsync(PrinterSettings settings)
    {
        printerName = settings.PrinterName;
        var groups = PrintableFiles().GroupBy(path => folderFiles.Contains(path) ? Path.GetDirectoryName(path) : null,
            StringComparer.OrdinalIgnoreCase).ToArray();
        if (groups.Length == 0)
            return;
        printCancellation = new CancellationTokenSource();
        CancellationToken token = printCancellation.Token;
        SetBusy(true);
        forceStop.Focus();
        try
        {
            for (int index = 0; index < groups.Length; index++)
            {
                printBatch = "PDF Page Counter " + Guid.NewGuid().ToString("N") + " ";
                var group = groups[index];
                string groupName = group.Key ?? "Individually added files";
                await PrintGroupAsync(settings, group.ToArray(), groups.Length == 1 ? null : groupName, token);
                if (token.IsCancellationRequested)
                    break;

                if (index + 1 < groups.Length &&
                    !AppDialog.ConfirmPrintNext(this, groupName, groups[index + 1].Key ?? "Individually added files"))
                {
                    status.Text = "Stopped. Remaining groups were not submitted.";
                    break;
                }
            }

            if (token.IsCancellationRequested)
            {
                await earlyQueueCleanup;
                // Check again after the print worker exits in case a job entered the queue during cancellation.
                bool cleared = await Task.Run(() => PrintQueueCleanup.CancelBatch(printerName, printBatch));
                status.Text = cleared ? "Stopped. Pages already sent may still print."
                    : "Stopped. Check the Windows print queue.";
            }
        }
        finally
        {
            printCancellation.Dispose();
            printCancellation = null;
            earlyQueueCleanup = null;
            printBatch = null;
            SetBusy(false);
        }
    }

    private async Task PrintGroupAsync(PrinterSettings settings, string[] selected, string groupName, CancellationToken token)
    {
        var failures = new List<string>();
        for (int index = 0; index < selected.Length && !token.IsCancellationRequested; index++)
        {
            string path = selected[index];
            status.Text = string.Format("Printing {0:N0} of {1:N0}: {2}", index + 1, selected.Length, Path.GetFileName(path));
            try
            {
                await Task.Run(() => DocumentWork.Print(path, settings, printBatch + Path.GetFileName(path), token), token);
            }
            catch (Exception error)
            {
                if (!token.IsCancellationRequested)
                    failures.Add(Path.GetFileName(path) + ": " + error.Message);
            }
        }
        if (token.IsCancellationRequested)
            return;

        status.Text = string.Format("{0:N0} of {1:N0} file(s) submitted to the printer.", selected.Length - failures.Count, selected.Length);
        if (!token.IsCancellationRequested && failures.Count != 0)
            AppDialog.ShowNotice(this, "Printing errors", (groupName == null ? "" : groupName + Environment.NewLine + Environment.NewLine) +
                string.Join(Environment.NewLine, failures.Take(8)) +
                (failures.Count > 8 ? Environment.NewLine + "… and " + (failures.Count - 8) + " more." : ""));
    }

    private void StopPrinting(object sender, EventArgs args)
    {
        if (printCancellation == null || printCancellation.IsCancellationRequested)
            return;

        forceStop.Enabled = false;
        status.Text = "Stopping printing…";
        earlyQueueCleanup = Task.Run(() => PrintQueueCleanup.CancelBatch(printerName, printBatch));
        printCancellation.Cancel();
    }
}

internal static class DocumentWork
{
    private static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff" };
    private static readonly string ImagePatterns = string.Join(";", ImageExtensions.Select(extension => "*" + extension));
    internal static readonly string FileFilter = "PDFs and images|*.pdf;" + ImagePatterns +
        "|PDF files (*.pdf)|*.pdf|Image files|" + ImagePatterns;

    internal static bool IsSupported(string path)
    {
        return IsPdf(path) || ImageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsPdf(string path)
    {
        return string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase);
    }

    internal static async Task<uint> CountAsync(string path)
    {
        if (IsPdf(path))
            return (await OpenPdfAsync(path, CancellationToken.None).ConfigureAwait(false)).PageCount;

        return await Task.Run(() =>
        {
            using (var input = File.OpenRead(path))
            using (var image = Image.FromStream(input, false, true))
                return 1u;
        }).ConfigureAwait(false);
    }

    private static async Task<PdfDocument> OpenPdfAsync(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var file = await StorageFile.GetFileFromPathAsync(path).AsTask(token).ConfigureAwait(false);
        return await PdfDocument.LoadFromFileAsync(file).AsTask(token).ConfigureAwait(false);
    }

    internal static decimal Charge(uint pages, decimal first, decimal extra)
    {
        return pages == 0 ? 0 : first + (pages - 1) * extra;
    }

    internal static void Print(string path, PrinterSettings settings, string jobName, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (IsPdf(path))
        {
            var pdf = OpenPdfAsync(path, token).GetAwaiter().GetResult();
            PrintPages(settings, jobName, token, pdf, null);
            return;
        }

        using (var input = File.OpenRead(path))
        using (var image = Image.FromStream(input, false, true))
            PrintPages(settings, jobName, token, null, image);
    }

    private static SizeF PageSize(PdfPage page, Image image)
    {
        if (page == null)
            return new SizeF(image.Width, image.Height);

        var size = page.Size;
        return new SizeF((float)size.Width, (float)size.Height);
    }

    private static void PrintPages(PrinterSettings settings, string jobName, CancellationToken token, PdfDocument pdf, Image image)
    {
        uint pageCount = pdf == null ? 1u : pdf.PageCount;
        if (pageCount == 0)
            throw new InvalidDataException("The PDF has no pages.");

        using (var job = new PrintDocument())
        {
            job.PrinterSettings = settings;
            job.DocumentName = jobName;
            job.PrintController = new StandardPrintController();
            uint index = 0;
            job.BeginPrint += (sender, args) => args.Cancel = token.IsCancellationRequested;
            job.QueryPageSettings += (sender, args) =>
            {
                if (token.IsCancellationRequested)
                {
                    args.Cancel = true;
                    return;
                }
                using (var page = pdf == null ? null : pdf.GetPage(index))
                {
                    var size = PageSize(page, image);
                    args.PageSettings.Landscape = size.Width > size.Height;
                }
            };
            job.PrintPage += (sender, args) =>
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    using (var page = pdf == null ? null : pdf.GetPage(index))
                    {
                        RectangleF area = args.PageSettings.PrintableArea;
                        var size = PageSize(page, image);
                        float scale = Math.Min(area.Width / size.Width, area.Height / size.Height);
                        float width = size.Width * scale;
                        float height = size.Height * scale;
                        var bounds = new RectangleF((area.Width - width) / 2, (area.Height - height) / 2, width, height);
                        if (page == null)
                            args.Graphics.DrawImage(image, bounds);
                        else
                            Render(page, args.Graphics, bounds, token);
                    }
                    args.HasMorePages = ++index < pageCount;
                }
                catch (OperationCanceledException)
                {
                    if (!token.IsCancellationRequested)
                        throw;
                    args.Cancel = true;
                }
                args.Cancel |= token.IsCancellationRequested;
            };
            job.Print();
        }
    }

    internal static void Render(PdfPage page, Graphics graphics, RectangleF bounds, CancellationToken token)
    {
        using (var stream = new InMemoryRandomAccessStream())
        {
            // The print surface uses hundredths of an inch. Render at 300 DPI.
            var options = new PdfPageRenderOptions { DestinationWidth = (uint)Math.Max(1, Math.Round(bounds.Width * 3)) };
            page.RenderToStreamAsync(stream, options).AsTask(token).GetAwaiter().GetResult();
            using (var input = stream.GetInputStreamAt(0).AsStreamForRead())
            using (var image = Image.FromStream(input))
                graphics.DrawImage(image, bounds);
        }
    }
}
