using System;
using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("PDF Page Counter")]
[assembly: AssemblyProduct("PDF Page Counter")]
[assembly: AssemblyCompany("UD")]
[assembly: AssemblyVersion("1.7.0.0")]

internal static class AppTheme
{
    internal static readonly Color Background = Color.FromArgb(20, 20, 23);
    internal static readonly Color Surface = Color.FromArgb(29, 29, 33);
    internal static readonly Color Raised = Color.FromArgb(40, 40, 46);
    internal static readonly Color Border = Color.FromArgb(73, 68, 76);
    internal static readonly Color Text = Color.FromArgb(245, 243, 246);
    internal static readonly Color Muted = Color.FromArgb(183, 178, 188);
    internal static readonly Color Accent = Color.FromArgb(255, 101, 112);
    internal static readonly Color Primary = Color.FromArgb(177, 31, 50);
    internal static readonly Color Selection = Color.FromArgb(99, 34, 46);
    internal static readonly Icon Icon = LoadIcon();
    internal static readonly Bitmap IconImage = LoadIconImage();

    private static Icon LoadIcon()
    {
        using (Stream stream = typeof(AppTheme).Assembly.GetManifestResourceStream("AppIcon.ico"))
            return new Icon(stream, 128, 128);
    }

    private static Bitmap LoadIconImage()
    {
        // Use the decoded Windows handle rather than WinForms' ICO-to-bitmap parser.
        using (var decoded = Icon.FromHandle(Icon.Handle))
            return decoded.ToBitmap();
    }

    internal static AppButton Button(string label, bool primary = false)
    {
        var button = new AppButton {
            Text = label, AutoSize = true, MinimumSize = new Size(96, 36), Margin = new Padding(0, 0, 8, 0),
            FlatStyle = FlatStyle.Flat, BackColor = primary ? Primary : Raised, ForeColor = Text,
            UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderColor = primary ? Primary : Border;
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(193, 42, 61) : Selection;
        button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(149, 22, 39) : Primary;
        return button;
    }

    internal static ContextMenuStrip ChoiceMenu()
    {
        return new ContextMenuStrip {
            BackColor = Raised, ForeColor = Text,
            Renderer = new ToolStripProfessionalRenderer(new ChoiceMenuColors()) { RoundedEdges = false }
        };
    }

    private sealed class ChoiceMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Raised; } }
        public override Color MenuBorder { get { return Muted; } }
        public override Color MenuItemBorder { get { return Accent; } }
        public override Color MenuItemSelected { get { return Selection; } }
        public override Color ImageMarginGradientBegin { get { return Surface; } }
        public override Color ImageMarginGradientMiddle { get { return Surface; } }
        public override Color ImageMarginGradientEnd { get { return Surface; } }
        public override Color CheckBackground { get { return Primary; } }
        public override Color CheckSelectedBackground { get { return Accent; } }
    }

    internal sealed class AppButton : Button
    {
        internal bool UpdateAvailable { get; set; }

        protected override void OnPaint(PaintEventArgs args)
        {
            if (Enabled)
            {
                base.OnPaint(args);
            }
            else
            {
                args.Graphics.Clear(Surface);
                using (var border = new Pen(Border))
                    args.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
                TextRenderer.DrawText(args.Graphics, Text, Font, ClientRectangle, Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            if (UpdateAvailable)
            {
                int size = Math.Max(8, Font.Height / 2);
                using (var dot = new SolidBrush(Accent))
                    args.Graphics.FillEllipse(dot, Width - size - 10, (Height - size) / 2, size, size);
            }
        }
    }

    internal static CheckBox CopyOption(string label, bool isChecked)
    {
        return new AppCheckBox {
            Text = label, Checked = isChecked, AutoSize = true, FlatStyle = FlatStyle.Flat
        };
    }

    private sealed class AppCheckBox : CheckBox
    {
        private int GlyphSize { get { return Math.Max(16, Font.Height); } }
        private const int LabelGap = 8;

        internal AppCheckBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.SingleLine);
            return new Size(GlyphSize + LabelGap + text.Width, Math.Max(GlyphSize, text.Height) + 4);
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            // Paint the whole control so the previous label cannot show through on a state change.
            using (var background = new SolidBrush(BackColor))
                args.Graphics.FillRectangle(background, ClientRectangle);

            int size = GlyphSize;
            var box = new Rectangle(0, (Height - size) / 2, size - 1, size - 1);
            Color border = Checked && Enabled ? Accent : Muted;
            using (var fill = new SolidBrush(Checked ? (Enabled ? Primary : Selection) : Background))
            using (var outline = new Pen(border))
            {
                args.Graphics.FillRectangle(fill, box);
                args.Graphics.DrawRectangle(outline, box);
            }

            if (Checked)
            {
                using (var tick = new Pen(Enabled ? Color.White : Muted, 2))
                    args.Graphics.DrawLines(tick, new[] {
                        new Point(box.X + size / 4, box.Y + size / 2),
                        new Point(box.X + size * 7 / 16, box.Y + size * 11 / 16),
                        new Point(box.X + size * 3 / 4, box.Y + size * 5 / 16)
                    });
            }

            int left = size + LabelGap;
            var label = new Rectangle(left, 0, Width - left, Height);
            TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
                (ShowKeyboardCues ? TextFormatFlags.Default : TextFormatFlags.HidePrefix);
            TextRenderer.DrawText(args.Graphics, Text, Font, label, Enabled ? (Checked ? Accent : AppTheme.Text) : Muted, flags);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(args.Graphics, label, AppTheme.Text, BackColor);
        }

        protected override void OnCheckedChanged(EventArgs args)
        {
            base.OnCheckedChanged(args);
            Invalidate();
        }
    }

    internal const decimal MaximumRate = 1000000000;

    internal static NumericUpDown Rate(decimal value)
    {
        var rate = new NumericUpDown {
            DecimalPlaces = 2, ThousandsSeparator = true, Maximum = MaximumRate,
            Value = value, Width = 145, TextAlign = HorizontalAlignment.Right, Increment = 1,
            BackColor = Background, ForeColor = Text, BorderStyle = BorderStyle.FixedSingle
        };
        foreach (Control child in rate.Controls)
        {
            // Keep the standard spinner's mouse and keyboard behavior, but recolor its native-looking surface.
            if (!(child is TextBox))
                child.Paint += PaintRateSpinner;
        }
        rate.EnabledChanged += (sender, args) =>
        {
            rate.BackColor = rate.Enabled ? Background : Surface;
            rate.ForeColor = rate.Enabled ? Text : Muted;
        };
        return rate;
    }

    private static void PaintRateSpinner(object sender, PaintEventArgs args)
    {
        var spinner = (Control)sender;
        int middle = spinner.Height / 2;
        int x = spinner.Width / 2;
        args.Graphics.Clear(spinner.Enabled ? Raised : Surface);
        using (var border = new Pen(Border))
        using (var arrow = new SolidBrush(spinner.Enabled ? Accent : Muted))
        {
            args.Graphics.DrawLine(border, 0, 0, 0, spinner.Height);
            args.Graphics.DrawLine(border, 0, middle, spinner.Width, middle);
            args.Graphics.FillPolygon(arrow, new[] {
                new Point(x - 3, middle / 2 + 2), new Point(x + 4, middle / 2 + 2), new Point(x, middle / 2 - 2)
            });
            args.Graphics.FillPolygon(arrow, new[] {
                new Point(x - 3, middle + middle / 2 - 2), new Point(x + 4, middle + middle / 2 - 2),
                new Point(x, middle + middle / 2 + 2)
            });
        }
    }
}

internal class AppWindow : Form
{
    internal AppWindow()
    {
        Font = new Font("Segoe UI", 10);
        BackColor = AppTheme.Background;
        ForeColor = AppTheme.Text;
        Icon = AppTheme.Icon;
        AutoScaleMode = AutoScaleMode.Dpi;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    protected override void OnHandleCreated(EventArgs args)
    {
        base.OnHandleCreated(args);
        // Windows 10 used the previous attribute ID before it was standardized.
        const int useImmersiveDarkMode = 20;
        int enabled = 1;
        if (DwmSetWindowAttribute(Handle, useImmersiveDarkMode, ref enabled, sizeof(int)) != 0)
            DwmSetWindowAttribute(Handle, useImmersiveDarkMode - 1, ref enabled, sizeof(int));

        // Windows 11 also lets us match the native caption and border to the app palette.
        const int borderColor = 34;
        const int captionColor = 35;
        const int textColor = 36;
        SetFrameColor(borderColor, AppTheme.Border);
        SetFrameColor(captionColor, AppTheme.Surface);
        SetFrameColor(textColor, AppTheme.Text);
    }

    private void SetFrameColor(int attribute, Color color)
    {
        int colorRef = ColorTranslator.ToWin32(color);
        DwmSetWindowAttribute(Handle, attribute, ref colorRef, sizeof(int));
    }
}

internal sealed class AppDialog : AppWindow
{
    private AppDialog(string title, string heading, Control details, string confirmText = null)
    {
        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new Size(440, 230);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var layout = new TableLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1,
            Dock = DockStyle.Fill, Padding = new Padding(22)
        };
        layout.Controls.Add(new PictureBox {
            Image = AppTheme.IconImage, SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(48, 48),
            Margin = new Padding(0, 0, 0, 8), TabStop = false
        });
        layout.Controls.Add(new Label {
            Text = heading, Font = new Font("Segoe UI", 17, FontStyle.Bold), ForeColor = AppTheme.Accent,
            AutoSize = true, Margin = new Padding(0, 0, 0, 8)
        });
        layout.Controls.Add(details);

        var close = AppTheme.Button(confirmText == null ? "Close" : "Stop batch", confirmText == null);
        if (confirmText == null)
        {
            close.Anchor = AnchorStyles.Right;
            close.Margin = new Padding(0, 16, 0, 0);
            close.DialogResult = DialogResult.OK;
            layout.Controls.Add(close);
            AcceptButton = close;
        }
        else
        {
            var buttons = new FlowLayoutPanel {
                AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right,
                Margin = new Padding(0, 16, 0, 0)
            };
            var confirm = AppTheme.Button(confirmText, true);
            confirm.DialogResult = DialogResult.OK;
            close.DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(close);
            buttons.Controls.Add(confirm);
            layout.Controls.Add(buttons);
        }
        Controls.Add(layout);
        CancelButton = close;
    }

    internal static void ShowAbout(Form owner, Task<Uri> update, Action<Uri> openDownload)
    {
        string version = typeof(AppDialog).Assembly.GetName().Version.ToString(3);
        var details = new Label {
            Text = "Version " + version + "\n\nCounts PDF pages and images, calculates hard- and soft-copy charges, and prints selected files. Each image counts as one page.\n\nDeveloper: UD\nContact: udaradhananjaya94@gmail.com",
            AutoSize = true, MaximumSize = new Size(386, 0), Margin = new Padding(0),
            ForeColor = AppTheme.Muted
        };
        var download = AppTheme.Button("Get New Version");
        download.BackColor = Color.FromArgb(25, 100, 62);
        download.FlatAppearance.BorderColor = Color.FromArgb(83, 194, 130);
        download.FlatAppearance.MouseOverBackColor = Color.FromArgb(32, 118, 73);
        download.FlatAppearance.MouseDownBackColor = Color.FromArgb(19, 78, 48);
        download.Margin = new Padding(0, 14, 0, 0);
        download.Visible = false;

        var content = new FlowLayoutPanel {
            AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0)
        };
        content.Controls.Add(details);
        content.Controls.Add(download);
        using (var dialog = new AppDialog("About " + owner.Text, owner.Text, content))
        {
            dialog.Shown += async (sender, args) =>
            {
                Uri asset = await update;
                if (asset == null || dialog.IsDisposed)
                    return;
                download.Click += (button, click) =>
                {
                    try
                    {
                        openDownload(asset);
                    }
                    catch (System.ComponentModel.Win32Exception)
                    {
                        ShowNotice(dialog, "Download could not open", "Windows couldn't open the GitHub download in your browser.");
                    }
                };
                download.Visible = true;
            };
            dialog.ShowDialog(owner);
        }
    }

    internal static void ShowNotice(Form owner, string heading, string message)
    {
        using (var dialog = new AppDialog(owner.Text, heading, NoticeDetails(message)))
            dialog.ShowDialog(owner);
    }

    internal static bool ConfirmPrintNext(Form owner, string currentGroup, string nextGroup)
    {
        string message = "Wait for the printer to finish, then collect the documents from:\n" + currentGroup +
            "\n\nNext group:\n" + nextGroup;
        using (var dialog = new AppDialog(owner.Text, "Collect printed documents", NoticeDetails(message), "Print Next"))
            return dialog.ShowDialog(owner) == DialogResult.OK;
    }

    private static RichTextBox NoticeDetails(string message)
    {
        return new RichTextBox {
            Text = message, ReadOnly = true, DetectUrls = false, TabStop = false, BorderStyle = BorderStyle.None,
            BackColor = AppTheme.Background, ForeColor = AppTheme.Text, Margin = new Padding(0),
            Size = new Size(386, 105)
        };
    }

    internal static bool ShowOptions(Form owner, bool showPrintForSoft, ref string preferredPrinter)
    {
        var softOption = AppTheme.CopyOption("Allow printing soft-only batches that use defaults", showPrintForSoft);
        var printers = new ComboBox {
            DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
            BackColor = AppTheme.Raised, ForeColor = AppTheme.Text, Width = 380,
            AccessibleName = "Default printer", Margin = new Padding(3, 0, 3, 12)
        };
        var installed = PrinterSettings.InstalledPrinters.Cast<string>()
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        printers.Items.Add("Use the Windows default printer");
        printers.Items.AddRange(installed);
        string currentPrinter = preferredPrinter;
        int selection = Array.FindIndex(installed, name => string.Equals(name, currentPrinter, StringComparison.OrdinalIgnoreCase));
        if (selection < 0 && !string.IsNullOrEmpty(preferredPrinter))
        {
            printers.Items.Add(preferredPrinter);
            printers.SelectedIndex = printers.Items.Count - 1;
        }
        else
            printers.SelectedIndex = selection + 1;

        var options = new FlowLayoutPanel {
            FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0)
        };
        options.Controls.Add(new Label {
            Text = "Default printer", AutoSize = true, ForeColor = AppTheme.Muted, Margin = new Padding(3, 0, 3, 5)
        });
        options.Controls.Add(printers);
        options.Controls.Add(softOption);
        using (var dialog = new AppDialog("PDF Page Counter Options", "Options", options))
        {
            dialog.ShowDialog(owner);
            preferredPrinter = printers.SelectedIndex > 0 ? (string)printers.SelectedItem : null;
            return softOption.Checked;
        }
    }
}

internal static class AppOptions
{
    private const string KeyPath = @"Software\UD\PDF Page Counter";
    private const string ValueName = "ShowPrintForSoftCopies";
    internal const string HardFirstRate = "HardFirstRate";
    internal const string HardExtraRate = "HardExtraRate";
    internal const string SoftFirstRate = "SoftFirstRate";
    internal const string SoftExtraRate = "SoftExtraRate";

    internal static bool ShowPrintForSoft
    {
        get { return Equals(Read(ValueName), 1); }
    }

    internal static string PreferredPrinter
    {
        get { return Read("PreferredPrinter") as string; }
    }

    private static object Read(string name)
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(KeyPath))
                return key == null ? null : key.GetValue(name);
        }
        catch (Exception)
        {
            return null;
        }
    }

    internal static decimal ReadRate(string name, decimal fallback)
    {
        decimal value;
        return decimal.TryParse(Read(name) as string, NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out value) && value >= 0 && value <= AppTheme.MaximumRate
            ? decimal.Round(value, 2) : fallback;
    }

    internal static bool SaveRates(decimal hardFirst, decimal hardExtra, decimal softFirst, decimal softExtra)
    {
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(KeyPath))
            {
                key.SetValue(HardFirstRate, hardFirst.ToString(CultureInfo.InvariantCulture));
                key.SetValue(HardExtraRate, hardExtra.ToString(CultureInfo.InvariantCulture));
                key.SetValue(SoftFirstRate, softFirst.ToString(CultureInfo.InvariantCulture));
                key.SetValue(SoftExtraRate, softExtra.ToString(CultureInfo.InvariantCulture));
            }
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    internal static bool Save(bool showPrintForSoft, string preferredPrinter)
    {
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(KeyPath))
            {
                key.SetValue(ValueName, showPrintForSoft ? 1 : 0, RegistryValueKind.DWord);
                key.SetValue("PreferredPrinter", preferredPrinter ?? "", RegistryValueKind.String);
            }
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
