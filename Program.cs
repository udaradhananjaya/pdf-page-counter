using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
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
    private readonly TableLayoutPanel layout = new TableLayoutPanel();
    private readonly HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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
        layout.Controls.Add(Bar(ButtonFor("Add PDFs…", SelectFiles), ButtonFor("Add Folder…", SelectFolder),
            ButtonFor("Remove Selected", RemoveSelected)), 0, 1);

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
        files.ReadOnly = true;
        files.AllowUserToAddRows = false;
        files.AllowUserToDeleteRows = false;
        files.AllowUserToResizeRows = false;
        files.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        files.RowTemplate.Height = 31;
        files.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "PDF file", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        files.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Pages", Width = 84 });
        files.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Charge (Rs.)", Width = 145 });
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
        rates.Controls.Add(Caption("Copy rates (Rs.)"), 0, 0);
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
        var totalBar = Bar(Caption("Total"), total);
        totalBar.Anchor = AnchorStyles.Right;
        totalBar.Controls[0].Margin = new Padding(0, 11, 8, 0);
        summary.Controls.Add(totalBar, 1, 0);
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
            control.DragEnter += PdfDragOver;
            control.DragOver += PdfDragOver;
            control.DragDrop += PdfDropped;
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
        using (var dialog = new OpenFileDialog { Filter = "PDF files (*.pdf)|*.pdf", Multiselect = true, RestoreDirectory = true })
            if (dialog.ShowDialog(this) == DialogResult.OK)
                AddFiles(dialog.FileNames);
    }

    private void SelectFolder(object sender, EventArgs args)
    {
        using (var dialog = new FolderBrowserDialog { Description = "Select a folder containing PDFs", ShowNewFolderButton = false })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;
            AddLocations(new[] { dialog.SelectedPath });
        }
    }

    private void PdfDragOver(object sender, DragEventArgs args)
    {
        args.Effect = !busy && args.Data.GetDataPresent(DataFormats.FileDrop) &&
            (args.AllowedEffect & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void PdfDropped(object sender, DragEventArgs args)
    {
        var dropped = args.Data.GetData(DataFormats.FileDrop) as string[];
        if (!busy && dropped != null)
            AddLocations(dropped);
    }

    private void AddLocations(IEnumerable<string> locations)
    {
        var pdfs = new List<string>();
        var errors = new List<string>();
        foreach (string location in locations)
        {
            try
            {
                if (Directory.Exists(location))
                    pdfs.AddRange(Directory.GetFiles(location).Where(IsPdf)
                        .OrderBy(path => path, StringComparer.CurrentCultureIgnoreCase));
                else if (IsPdf(location) && File.Exists(location))
                    pdfs.Add(location);
            }
            catch (Exception error)
            {
                errors.Add(location + ": " + error.Message);
            }
        }

        if (pdfs.Count > 0)
            AddFiles(pdfs);
        if (errors.Count > 0)
            AppDialog.ShowNotice(this, "Unable to read some locations", string.Join(Environment.NewLine, errors));
        else if (pdfs.Count == 0)
            status.Text = "No PDFs found in the selected files or folders.";
    }

    private static bool IsPdf(string path)
    {
        return string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase);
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
            if (!paths.Add(path))
                continue;
            var row = files.Rows[files.Rows.Add(Path.GetFileName(path), NotCounted, NotCounted)];
            row.Tag = path;
            row.Cells[0].ToolTipText = path;
        }
        files.ClearSelection();
        ClearResults();
    }

    private void RemoveSelected(object sender, EventArgs args)
    {
        foreach (var row in files.SelectedRows.Cast<DataGridViewRow>().ToArray())
        {
            paths.Remove((string)row.Tag);
            files.Rows.Remove(row);
        }
        ClearResults();
    }

    private void Reset(object sender, EventArgs args)
    {
        files.Rows.Clear();
        paths.Clear();
        hard.Checked = true;
        soft.Checked = false;
        hardFirst.Value = DefaultHardFirst;
        hardExtra.Value = DefaultHardExtra;
        softFirst.Value = DefaultSoftFirst;
        softExtra.Value = DefaultSoftExtra;
        ClearResults();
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
        hardFirst.Enabled = hardExtra.Enabled = hard.Checked;
        softFirst.Enabled = softExtra.Enabled = soft.Checked;
        ClearResults();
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
        status.Text = paths.Count == 0 ? "Add or drop PDFs and folders here." : string.Format("{0:N0} PDF(s) selected", paths.Count);
        count.Enabled = paths.Count > 0 && (hard.Checked || soft.Checked);
        UpdatePrintButton();
    }

    private void UpdatePrintButton()
    {
        print.Visible = printCancellation == null && (hard.Checked || (soft.Checked && showPrintForSoft));
        print.Enabled = !busy && paths.Count > 0;
    }

    private void SetBusy(bool value)
    {
        busy = value;
        foreach (Control control in layout.Controls)
            if (control != forceStop.Parent)
                control.Enabled = !value;
        foreach (Control control in forceStop.Parent.Controls)
            control.Enabled = !value;
        count.Enabled = !value && paths.Count > 0 && (hard.Checked || soft.Checked);
        UpdatePrintButton();
        forceStop.Visible = printCancellation != null;
        forceStop.Enabled = printCancellation != null && !printCancellation.IsCancellationRequested;
    }

    private async void CountFiles(object sender, EventArgs args)
    {
        ClearResults();
        decimal first = (hard.Checked ? hardFirst.Value : 0) + (soft.Checked ? softFirst.Value : 0);
        decimal extra = (hard.Checked ? hardExtra.Value : 0) + (soft.Checked ? softExtra.Value : 0);
        long pages = 0;
        decimal sum = 0;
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
                    uint pageCount = (await PdfWork.OpenAsync(path)).PageCount;
                    decimal charge = PdfWork.Charge(pageCount, first, extra);
                    pages += pageCount;
                    sum += charge;
                    row.Cells[1].Value = pageCount.ToString("N0");
                    row.Cells[2].Value = charge.ToString("N2");
                }
                catch (Exception error)
                {
                    failures++;
                    row.Cells[1].Value = "Error";
                    row.Cells[1].ToolTipText = error.Message;
                }
            }
            status.Text = string.Format("{0:N0} page(s) across {1:N0} PDF(s)", pages, paths.Count - failures);
            if (failures > 0)
                status.Text += string.Format(" · {0:N0} failed", failures);
            if (failures < paths.Count)
                total.Text = (failures == 0 ? "Rs. " : "Partial: Rs. ") + sum.ToString("N2");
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
        var selected = files.Rows.Cast<DataGridViewRow>().Select(row => (string)row.Tag).ToArray();
        var failures = new List<string>();
        printCancellation = new CancellationTokenSource();
        CancellationToken token = printCancellation.Token;
        printBatch = "PDF Page Counter " + Guid.NewGuid().ToString("N") + " ";
        SetBusy(true);
        forceStop.Focus();
        try
        {
            for (int index = 0; index < selected.Length; index++)
            {
                if (token.IsCancellationRequested)
                    break;
                string path = selected[index];
                status.Text = string.Format("Printing {0:N0} of {1:N0}: {2}", index + 1, selected.Length, Path.GetFileName(path));
                try
                {
                    await Task.Run(() => PdfWork.Print(path, settings, printBatch + Path.GetFileName(path), token), token);
                }
                catch (Exception error)
                {
                    if (!token.IsCancellationRequested)
                        failures.Add(Path.GetFileName(path) + ": " + error.Message);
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
            else
                status.Text = string.Format("{0:N0} of {1:N0} PDF(s) submitted to the printer.", selected.Length - failures.Count, selected.Length);
        }
        finally
        {
            printCancellation.Dispose();
            printCancellation = null;
            earlyQueueCleanup = null;
            SetBusy(false);
        }
        if (!token.IsCancellationRequested && failures.Count != 0)
            AppDialog.ShowNotice(this, "Printing errors", string.Join(Environment.NewLine, failures.Take(8)) +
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

internal static class PdfWork
{
    internal static async Task<PdfDocument> OpenAsync(string path, CancellationToken token = default(CancellationToken))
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
        PdfDocument pdf = OpenAsync(path, token).GetAwaiter().GetResult();
        if (pdf.PageCount == 0)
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
                using (var page = pdf.GetPage(index))
                    args.PageSettings.Landscape = page.Size.Width > page.Size.Height;
            };
            job.PrintPage += (sender, args) =>
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    using (var page = pdf.GetPage(index))
                    {
                        RectangleF area = args.PageSettings.PrintableArea;
                        float scale = Math.Min(area.Width / (float)page.Size.Width, area.Height / (float)page.Size.Height);
                        float width = (float)page.Size.Width * scale;
                        float height = (float)page.Size.Height * scale;
                        var bounds = new RectangleF((area.Width - width) / 2, (area.Height - height) / 2, width, height);
                        Render(page, args.Graphics, bounds, token);
                    }
                    args.HasMorePages = ++index < pdf.PageCount;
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
