using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ResetAnyDesk
{
    internal sealed partial class ResetForm : Form
    {
        const int WindowWidth = 424;
        const int WindowHeight = 372;
        const int CaptionMouseDown = 0x00A1;
        const int CaptionArea = 2;
        readonly Func<ResetResult> reset;
        readonly Panel card;
        readonly Panel badge;
        readonly PictureBox logo;
        readonly Panel warning;
        readonly Label previewLabel;
        readonly Label heading;
        readonly Label body;
        readonly Label warningText;
        readonly ResetProgress progress;
        readonly Button yes;
        readonly Button no;
        readonly Button closeButton;
        readonly LanguageButton br;
        readonly LanguageButton uk;
        TextBox details;
        bool busy;

        internal ResetForm(Func<ResetResult> reset, Action<ResetForm> confirm = null, bool preview = false)
        {
            this.reset = reset;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(WindowWidth, WindowHeight);
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = ResetTheme.Surface;
            card = new Panel { Name = "ResetCard", BackColor = BackColor, Dock = DockStyle.Fill };
            Controls.Add(card);
            card.MouseDown += DragWindow;

            closeButton = new ResetButton(false) { Name = "CloseWindow", Text = "×", TabIndex = 4 };
            closeButton.Click += delegate { Close(); };
            br = new LanguageButton("BR", "Português (Brasil)") { TabIndex = 2 };
            uk = new LanguageButton("UK", "English (UK)") { TabIndex = 3 };
            br.Click += delegate { SelectLanguage(false); };
            uk.Click += delegate { SelectLanguage(true); };
            if (preview)
            {
                previewLabel = new Label
                {
                    Name = "PreviewLabel",
                    ForeColor = ResetTheme.SecondaryInk,
                    TextAlign = ContentAlignment.MiddleCenter
                };
                previewLabel.MouseDown += DragWindow;
                card.Controls.Add(previewLabel);
            }

            badge = new ResetSurface(ResetTheme.Badge, 15, 58);
            var logoBitmap = Icon.ToBitmap();
            logo = new PictureBox { Image = logoBitmap, SizeMode = PictureBoxSizeMode.Zoom };
            logo.Disposed += delegate { logoBitmap.Dispose(); };
            badge.Controls.Add(logo);
            heading = new Label { Name = "Heading", ForeColor = ResetTheme.Ink, TextAlign = ContentAlignment.MiddleCenter };
            body = new Label { ForeColor = ResetTheme.SecondaryInk, TextAlign = ContentAlignment.MiddleCenter };
            warning = new ResetSurface(ResetTheme.SecondarySurface, 12, 58);
            warningText = new Label { ForeColor = ResetTheme.Ink, TextAlign = ContentAlignment.MiddleCenter };
            warning.Controls.Add(warningText);
            progress = new ResetProgress { Visible = false, BackColor = card.BackColor };

            yes = new ResetButton(true) { Name = "ConfirmReset", TabIndex = 1 };
            yes.Click += delegate
            {
                if (confirm == null) StartReset(reset);
                else confirm(this);
            };
            no = new ResetButton(false) { Name = "CancelReset", TabIndex = 0, DialogResult = DialogResult.Cancel };
            no.Click += delegate { Close(); };
            card.Controls.AddRange(new Control[] { closeButton, br, uk, badge, heading, body, warning, progress, yes, no });
            CancelButton = no;
            AcceptButton = no;
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (busy) e.Cancel = true; };
            Shown += delegate { no.Focus(); };
            SelectLanguage(I18n.English);
        }

        void SelectLanguage(bool english)
        {
            I18n.English = english;
            br.Primary = !english;
            uk.Primary = english;
            Text = "Reset AnyDesk";
            if (previewLabel != null)
            {
                previewLabel.Text = I18n.Get("Preview");
                Text += " — " + previewLabel.Text;
            }
            closeButton.AccessibleName = I18n.Get("Close");
            heading.Text = I18n.Get("ConfirmTitle");
            body.Text = I18n.Get("ConfirmBody");
            warningText.Text = I18n.Get("Warning");
            progress.AccessibleName = I18n.Get("Progress");
            yes.Text = I18n.Get("Reset");
            no.Text = I18n.Get("Cancel");
            if (IsHandleCreated) FitToMonitor();
        }

        void StartReset(Func<ResetResult> operation)
        {
            if (busy) return;
            busy = true;
            closeButton.Enabled = false;
            yes.Visible = no.Visible = false;
            br.Visible = uk.Visible = false;
            warning.Hide();
            heading.Text = I18n.Get("ProgressTitle");
            body.Text = I18n.Get("ProgressBody");
            FitToMonitor();
            progress.Show();
            progress.Start();
            BackgroundWorker task = new BackgroundWorker();
            task.DoWork += delegate(object sender, DoWorkEventArgs e) { e.Result = operation(); };
            task.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e)
            {
                task.Dispose();
                busy = false;
                closeButton.Enabled = true;
                progress.Stop();
                progress.Hide();
                if (e.Error == null)
                {
                    ShowResult((ResetResult)e.Result);
                    return;
                }
                ShowNotice(I18n.Get("ResetError"), e.Error.Message);
            };
            task.RunWorkerAsync();
        }

        void ShowResult(ResetResult result)
        {
            if (result.ErrorCount > 0)
            {
                string errors = String.Join("\r\n", result.Errors);
                string summary = result.Found == 0 ? I18n.Get("NotStarted") : I18n.Get("Partial");
                ShowNotice(I18n.Get("Incomplete"), summary + "\r\n\r\n" + errors +
                    (result.ErrorCount > result.Errors.Count ? "\r\n" + I18n.Get("MoreErrors") : "") +
                    "\r\n\r\n" + I18n.Get("Retry"));
            }
            else if (result.Found == 0)
                ShowNotice(I18n.Get("NoFolders"), I18n.Get("NoFoldersBody"));
            else
                ShowSuccessAnimation();
        }

        void ShowNotice(string title, string message)
        {
            heading.Text = title;
            body.Hide();
            details = new TextBox
            {
                AccessibleName = I18n.Get("Details"),
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = card.BackColor,
                ForeColor = ResetTheme.SecondaryInk,
                Text = message
            };
            card.Controls.Add(details);
            no.Text = I18n.Get("Close");
            FitToMonitor();
            no.Show();
            no.Focus();
        }

        void ShowSuccessAnimation()
        {
            foreach (Control control in card.Controls)
                if (control != closeButton) control.Hide();
            AcceptButton = null;
            CancelButton = closeButton;
            var animation = new SuccessAnimation { BackColor = card.BackColor };
            animation.MouseDown += DragWindow;
            card.Controls.Add(animation);
            closeButton.Focus();
            animation.Play(this);
        }

        protected override void OnLoad(EventArgs e)
        {
            FitToMonitor();
            CenterToScreen();
            base.OnLoad(e);
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            FitToMonitor();
        }

        // .NET Framework 4.5 does not expose the per-monitor DPI event.
        protected override void WndProc(ref Message message)
        {
            const int DpiChanged = 0x02E0, DisplayChange = 0x007E, SettingChange = 0x001A;
            if (message.Msg == DpiChanged && card != null)
            {
                IntPtr rect = message.LParam;
                var suggested = Rectangle.FromLTRB(Marshal.ReadInt32(rect), Marshal.ReadInt32(rect, 4),
                    Marshal.ReadInt32(rect, 8), Marshal.ReadInt32(rect, 12));
                FitToMonitor(suggested, (int)message.WParam & 0xffff);
                return;
            }
            base.WndProc(ref message);
            if ((message.Msg == DisplayChange || message.Msg == SettingChange) && Visible)
                FitToMonitor();
        }

        [DllImport("user32.dll")]
        static extern int GetDpiForWindow(IntPtr window);

        void FitToMonitor()
        {
            int dpi;
            try { dpi = GetDpiForWindow(Handle); }
            catch (EntryPointNotFoundException)
            {
                using (var graphics = CreateGraphics()) dpi = (int)graphics.DpiX;
            }
            FitToMonitor(Bounds, dpi);
        }

        void FitToMonitor(Rectangle target, int dpi)
        {
            Rectangle area = Screen.FromRectangle(target).WorkingArea;
            FitContent(area.Size, dpi);
            Location = new Point(Math.Max(area.Left, Math.Min(target.Left, area.Right - Width)),
                Math.Max(area.Top, Math.Min(target.Top, area.Bottom - Height)));
        }

        float scale;
        int Px(int logical) { return (int)Math.Round(logical * scale); }

        internal void FitContent(Size available, int dpi)
        {
            if (available.Width <= 0 || available.Height <= 0 || dpi <= 0) return;
            float factor = Math.Min(dpi / 96f, Math.Min(available.Width / (float)WindowWidth, available.Height / (float)WindowHeight));
            card.SuspendLayout();
            do
            {
                if (scale != factor)
                {
                    Font oldBody = Font, oldHeading = heading.Font, oldClose = closeButton.Font;
                    Font = new Font("Segoe UI", 13.33f * factor, GraphicsUnit.Pixel);
                    heading.Font = new Font("Segoe UI", 26.67f * factor, FontStyle.Bold, GraphicsUnit.Pixel);
                    closeButton.Font = new Font("Segoe UI", 18.67f * factor, GraphicsUnit.Pixel);
                    if (scale != 0)
                    {
                        oldBody.Dispose();
                        oldHeading.Dispose();
                        oldClose.Dispose();
                    }
                    scale = factor;
                }
                int width = Px(WindowWidth);
                int height = LayoutCard();
                if (height <= available.Height)
                {
                    ClientSize = new Size(width, height);
                    Size actual = ClientSize;
                    if (actual.Width >= width && actual.Height >= height) break;

                    // Windows can grant a smaller client area than requested.
                    available = new Size(Math.Min(available.Width, actual.Width), Math.Min(available.Height, actual.Height));
                }
                factor = Math.Min(available.Width / (float)WindowWidth, factor * (available.Height - 1f) / height);
            } while (factor > 0);
            card.ResumeLayout();
        }

        int LayoutCard()
        {
            int width = Px(WindowWidth);
            int margin = Px(32);
            int inner = width - 2 * margin;
            int buttonWidth = (inner - Px(12)) / 2;
            int buttonHeight = Math.Max(Px(44), Font.Height + Px(12));
            int closeArea = Px(46);
            card.Padding = new Padding(closeArea, Px(16), closeArea, Px(16));
            closeButton.SetBounds(width - closeArea, Px(12), Px(34), Px(34));
            br.SetBounds(Px(12), Px(12), Px(62), Px(34));
            uk.SetBounds(br.Right, br.Top, br.Width, br.Height);
            if (previewLabel != null)
                previewLabel.SetBounds(br.Left, br.Bottom, br.Width * 2, Px(26));
            badge.SetBounds((width - Px(58)) / 2, Px(27), Px(58), Px(58));
            logo.SetBounds(Px(12), Px(12), Px(34), Px(34));

            int titleWidth = width - Px(44);
            int titleHeight = Math.Max(Px(43), heading.GetPreferredSize(new Size(titleWidth, 0)).Height);
            heading.SetBounds(Px(22), badge.Bottom + Px(17), titleWidth, titleHeight);
            int textWidth = width - 2 * closeArea;
            int textHeight = Math.Max(Px(53), body.GetPreferredSize(new Size(textWidth, 0)).Height);
            body.SetBounds(closeArea, heading.Bottom + Px(5), textWidth, textHeight);
            int warningWidth = inner - 2 * Px(15);
            int warningHeight = Math.Max(Px(58), warningText.GetPreferredSize(new Size(warningWidth, 0)).Height + Px(14));
            warning.SetBounds(margin, body.Bottom + Px(15), inner, warningHeight);
            warningText.SetBounds(Px(15), Px(7), warningWidth, warningHeight - 2 * Px(7));
            progress.SetBounds((width - Px(192)) / 2, body.Bottom + Px(34), Px(192), Px(5));

            int top = Math.Max(Px(301), warning.Bottom + Px(14));
            yes.SetBounds(width - margin - buttonWidth, top, buttonWidth, buttonHeight);
            no.SetBounds(details == null ? margin : (width - buttonWidth) / 2, top, buttonWidth, buttonHeight);
            if (details != null)
            {
                details.SetBounds(body.Left, body.Top, body.Width, no.Top - body.Top - Px(16));
                // Use the native edit control's wrapping, including unbroken file paths.
                int lines = details.GetLineFromCharIndex(details.TextLength) + 1;
                bool scroll = lines * details.Font.Height > details.ClientSize.Height;
                details.ScrollBars = scroll ? ScrollBars.Vertical : ScrollBars.None;
                details.TextAlign = scroll ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            }
            return no.Bottom + Px(27);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed && scale != 0)
            {
                Font.Dispose();
                heading.Font.Dispose();
                closeButton.Font.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnClientSizeChanged(EventArgs e)
        {
            base.OnClientSizeChanged(e);
            if (FormBorderStyle != FormBorderStyle.None || ClientSize.Width == 0 || ClientSize.Height == 0) return;
            using (var path = ResetTheme.Rounded(ClientRectangle, 20f * ClientSize.Height / WindowHeight))
                Region = new Region(path);
        }

        void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Point point = ((Control)sender).PointToScreen(e.Location);
            if (PointToClient(point).Y >= closeButton.Bottom) return;
            ReleaseCapture();
            int coordinates = (point.Y << 16) | (point.X & 0xFFFF);
            SendMessage(Handle, CaptionMouseDown, new IntPtr(CaptionArea), new IntPtr(coordinates));
        }

        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    }
}
