using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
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
    private readonly NumericUpDown hardFirst = AppTheme.Rate(500);
    private readonly NumericUpDown hardExtra = AppTheme.Rate(200);
    private readonly NumericUpDown softFirst = AppTheme.Rate(300);
    private readonly NumericUpDown softExtra = AppTheme.Rate(100);
    private readonly Label status = new Label { AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label total = new Label { AutoSize = true, Text = NotCounted, ForeColor = AppTheme.Accent, Font = new Font("Segoe UI", 20, FontStyle.Bold) };
    private readonly TableLayoutPanel layout = new TableLayoutPanel();
    private readonly HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private Button count;
    private Button print;
    private bool busy;

    internal CounterForm()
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
            Text = Text, AutoSize = true, Font = new Font("Segoe UI", 22, FontStyle.Bold),
            Margin = new Padding(0), Anchor = AnchorStyles.Left
        }, 0, 0);
        var about = ButtonFor("About", (sender, args) => AppDialog.ShowAbout(this));
        about.Margin = new Padding(0);
        about.Anchor = AnchorStyles.Right;
        header.Controls.Add(about, 1, 0);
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
        layout.Controls.Add(Bar(count, ButtonFor("Reset", Reset), print), 0, 5);
        AcceptButton = count;
        hard.CheckedChanged += PricingChanged;
        soft.CheckedChanged += PricingChanged;
        foreach (var rate in new[] { hardFirst, hardExtra, softFirst, softExtra })
            rate.ValueChanged += PricingChanged;
        FormClosing += (sender, args) => { if (busy) args.Cancel = true; };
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
            try
            {
                var pdfs = Directory.GetFiles(dialog.SelectedPath, "*")
                    .Where(path => string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(path => path, StringComparer.CurrentCultureIgnoreCase).ToArray();
                if (pdfs.Length == 0)
                    AppDialog.ShowNotice(this, "No PDFs found", "No PDF files were found in this folder.");
                AddFiles(pdfs);
            }
            catch (Exception error)
            {
                AppDialog.ShowNotice(this, "Unable to open folder", error.Message);
            }
        }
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
        hardFirst.Value = 500;
        hardExtra.Value = 200;
        softFirst.Value = 300;
        softExtra.Value = 100;
        ClearResults();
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
        status.Text = paths.Count == 0 ? "Add PDFs to get started." : string.Format("{0:N0} PDF(s) selected", paths.Count);
        count.Enabled = paths.Count > 0 && (hard.Checked || soft.Checked);
        print.Enabled = paths.Count > 0;
    }

    private void SetBusy(bool value)
    {
        busy = value;
        layout.Enabled = !value;
        UseWaitCursor = value;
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
        if (!settings.IsValid || !settings.IsDefaultPrinter)
        {
            AppDialog.ShowNotice(this, "No default printer", "Windows does not have an available default printer.");
            return;
        }

        string defaultPrinter = settings.PrinterName;
        settings.PrinterName = defaultPrinter;
        settings.Copies = 1;
        var selected = files.Rows.Cast<DataGridViewRow>().Select(row => (string)row.Tag).ToArray();
        var failures = new List<string>();
        SetBusy(true);
        try
        {
            foreach (string path in selected)
            {
                status.Text = "Printing " + Path.GetFileName(path) + "…";
                try
                {
                    await Task.Run(() => PdfWork.Print(path, settings));
                }
                catch (Exception error)
                {
                    failures.Add(Path.GetFileName(path) + ": " + error.Message);
                }
            }
            status.Text = string.Format("{0:N0} of {1:N0} PDF(s) submitted to the printer.", selected.Length - failures.Count, selected.Length);
        }
        finally
        {
            SetBusy(false);
        }
        if (failures.Count != 0)
            AppDialog.ShowNotice(this, "Printing errors", string.Join(Environment.NewLine, failures.Take(8)) +
                (failures.Count > 8 ? Environment.NewLine + "… and " + (failures.Count - 8) + " more." : ""));
    }
}

internal static class PdfWork
{
    internal static async Task<PdfDocument> OpenAsync(string path)
    {
        var file = await StorageFile.GetFileFromPathAsync(path).AsTask().ConfigureAwait(false);
        return await PdfDocument.LoadFromFileAsync(file).AsTask().ConfigureAwait(false);
    }

    internal static decimal Charge(uint pages, decimal first, decimal extra)
    {
        return pages == 0 ? 0 : first + (pages - 1) * extra;
    }

    internal static void Print(string path, PrinterSettings settings)
    {
        PdfDocument pdf = OpenAsync(path).GetAwaiter().GetResult();
        if (pdf.PageCount == 0)
            throw new InvalidDataException("The PDF has no pages.");

        using (var job = new PrintDocument())
        {
            job.PrinterSettings = settings;
            job.DocumentName = Path.GetFileName(path);
            job.PrintController = new StandardPrintController();
            uint index = 0;
            job.QueryPageSettings += (sender, args) =>
            {
                using (var page = pdf.GetPage(index))
                    args.PageSettings.Landscape = page.Size.Width > page.Size.Height;
            };
            job.PrintPage += (sender, args) =>
            {
                using (var page = pdf.GetPage(index))
                {
                    RectangleF area = args.PageSettings.PrintableArea;
                    float scale = Math.Min(area.Width / (float)page.Size.Width, area.Height / (float)page.Size.Height);
                    float width = (float)page.Size.Width * scale;
                    float height = (float)page.Size.Height * scale;
                    var bounds = new RectangleF((area.Width - width) / 2, (area.Height - height) / 2, width, height);
                    Render(page, args.Graphics, bounds);
                }
                args.HasMorePages = ++index < pdf.PageCount;
            };
            job.Print();
        }
    }

    internal static void Render(PdfPage page, Graphics graphics, RectangleF bounds)
    {
        using (var stream = new InMemoryRandomAccessStream())
        {
            // The print surface uses hundredths of an inch. Render at 300 DPI.
            var options = new PdfPageRenderOptions { DestinationWidth = (uint)Math.Max(1, Math.Round(bounds.Width * 3)) };
            page.RenderToStreamAsync(stream, options).AsTask().GetAwaiter().GetResult();
            using (var input = stream.GetInputStreamAt(0).AsStreamForRead())
            using (var image = Image.FromStream(input))
                graphics.DrawImage(image, bounds);
        }
    }
}
