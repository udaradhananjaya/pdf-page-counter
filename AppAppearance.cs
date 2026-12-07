using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("PDF Page Counter")]
[assembly: AssemblyProduct("PDF Page Counter")]
[assembly: AssemblyCompany("UD")]
[assembly: AssemblyVersion("1.1.0.0")]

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

    internal static Button Button(string label, bool primary = false)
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

    private sealed class AppButton : Button
    {
        protected override void OnPaint(PaintEventArgs args)
        {
            if (Enabled)
            {
                base.OnPaint(args);
                return;
            }

            args.Graphics.Clear(Surface);
            using (var border = new Pen(Border))
                args.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(args.Graphics, Text, Font, ClientRectangle, Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    internal static CheckBox CopyOption(string label, bool isChecked)
    {
        var option = new CheckBox {
            Text = label, Checked = isChecked, AutoSize = true, FlatStyle = FlatStyle.Flat, ForeColor = Text
        };
        option.FlatAppearance.BorderColor = Muted;
        option.FlatAppearance.CheckedBackColor = Primary;
        return option;
    }

    internal static NumericUpDown Rate(decimal value)
    {
        var rate = new NumericUpDown {
            DecimalPlaces = 2, ThousandsSeparator = true, Maximum = 1000000000,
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
    private AppDialog(string title, string heading, Control details)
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

        var close = AppTheme.Button("Close", true);
        close.Anchor = AnchorStyles.Right;
        close.Margin = new Padding(0, 16, 0, 0);
        close.DialogResult = DialogResult.OK;
        layout.Controls.Add(close);
        Controls.Add(layout);
        AcceptButton = CancelButton = close;
    }

    internal static void ShowAbout(Form owner)
    {
        string version = typeof(AppDialog).Assembly.GetName().Version.ToString(3);
        var details = new Label {
            Text = "Version " + version + "\n\nCounts PDF pages, calculates hard- and soft-copy charges, and prints selected PDFs.\n\nDeveloper: UD\nContact: udaradhananjaya94@gmail.com",
            AutoSize = true, MaximumSize = new Size(386, 0), Margin = new Padding(0),
            ForeColor = AppTheme.Muted
        };
        using (var dialog = new AppDialog("About " + owner.Text, owner.Text, details))
            dialog.ShowDialog(owner);
    }

    internal static void ShowNotice(Form owner, string heading, string message)
    {
        var details = new RichTextBox {
            Text = message, ReadOnly = true, DetectUrls = false, TabStop = false, BorderStyle = BorderStyle.None,
            BackColor = AppTheme.Background, ForeColor = AppTheme.Text, Margin = new Padding(0),
            Size = new Size(386, 105)
        };
        using (var dialog = new AppDialog(owner.Text, heading, details))
            dialog.ShowDialog(owner);
    }

    internal static bool ShowOptions(Form owner, bool showPrintForSoft)
    {
        var option = AppTheme.CopyOption("Show Print All when only Soft copies are selected", showPrintForSoft);
        using (var dialog = new AppDialog("PDF Page Counter Options", "Options", option))
        {
            dialog.ShowDialog(owner);
            return option.Checked;
        }
    }
}

internal static class AppOptions
{
    private const string KeyPath = @"Software\UD\PDF Page Counter";
    private const string ValueName = "ShowPrintForSoftCopies";

    internal static bool ShowPrintForSoft
    {
        get
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(KeyPath))
                    return key != null && Equals(key.GetValue(ValueName), 1);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    internal static bool Save(bool showPrintForSoft)
    {
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(KeyPath))
                key.SetValue(ValueName, showPrintForSoft ? 1 : 0, RegistryValueKind.DWord);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
