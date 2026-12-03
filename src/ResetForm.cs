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
        const int CloseSize = 34;
        const int CloseMargin = 12;
        const int CaptionMouseDown = 0x00A1;
        const int CaptionArea = 2;
        readonly Func<ResetResult> reset;
        readonly Panel card;
        readonly Panel warning;
        readonly Label heading;
        readonly Label body;
        readonly ResetProgress progress;
        readonly Button yes;
        readonly Button no;
        readonly Button closeButton;
        bool busy;

        internal ResetForm(Func<ResetResult> reset, Action<ResetForm> confirm = null, bool preview = false)
        {
            this.reset = reset;
            Text = preview ? "Reset AnyDesk — Prévia" : "Reset AnyDesk";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle = FormBorderStyle.None;
            ClientSize = new Size(WindowWidth, WindowHeight);
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10F);
            BackColor = ResetTheme.Surface;
            int closeArea = CloseSize + CloseMargin;
            card = new Panel
            {
                Name = "ResetCard",
                BackColor = BackColor,
                Dock = DockStyle.Fill,
                Padding = new Padding(closeArea, 16, closeArea, 16)
            };
            Controls.Add(card);

            closeButton = new ResetButton(false)
            {
                Name = "CloseWindow",
                AccessibleName = "Fechar",
                Text = "×",
                Font = new Font(Font.FontFamily, 14F),
                TabIndex = 2
            };
            closeButton.SetBounds(WindowWidth - closeArea, CloseMargin, CloseSize, CloseSize);
            closeButton.Click += delegate { Close(); };
            card.Controls.Add(closeButton);
            card.MouseDown += DragWindow;
            if (preview)
            {
                var previewLabel = new Label
                {
                    Name = "PreviewLabel",
                    Text = "Prévia",
                    ForeColor = ResetTheme.SecondaryInk,
                    TextAlign = ContentAlignment.MiddleLeft
                };
                previewLabel.SetBounds(16, CloseMargin, 76, CloseSize);
                previewLabel.MouseDown += DragWindow;
                card.Controls.Add(previewLabel);
            }

            var badge = new ResetSurface(ResetTheme.Badge, 15, 58);
            badge.SetBounds(183, 27, 58, 58);
            var logoBitmap = Icon.ToBitmap();
            var logo = new PictureBox
            {
                Image = logoBitmap,
                SizeMode = PictureBoxSizeMode.Zoom
            };
            logo.Disposed += delegate { logoBitmap.Dispose(); };
            logo.SetBounds(12, 12, 34, 34);
            badge.Controls.Add(logo);
            card.Controls.Add(badge);

            heading = new Label
            {
                Text = "Redefinir o AnyDesk?",
                Font = new Font(Font.FontFamily, 20F, FontStyle.Bold),
                ForeColor = ResetTheme.Ink,
                TextAlign = ContentAlignment.MiddleCenter
            };
            heading.SetBounds(22, 102, 380, 43);
            card.Controls.Add(heading);
            body = new Label
            {
                Text = "Isso apaga as configurações e o histórico local e altera o código de identificação deste dispositivo.",
                ForeColor = ResetTheme.SecondaryInk,
                TextAlign = ContentAlignment.MiddleCenter
            };
            body.SetBounds(46, 150, 332, 53);
            card.Controls.Add(body);

            warning = new ResetSurface(ResetTheme.SecondarySurface, 12, 58);
            warning.SetBounds(32, 218, 360, 58);
            var warningText = new Label
            {
                Text = "Feche o AnyDesk por completo, incluindo o serviço do Windows, antes de continuar.",
                ForeColor = ResetTheme.Ink,
                TextAlign = ContentAlignment.MiddleCenter
            };
            warningText.SetBounds(15, 5, 330, 48);
            warning.Controls.Add(warningText);
            card.Controls.Add(warning);

            progress = new ResetProgress { Visible = false, BackColor = card.BackColor };
            progress.SetBounds(116, 237, 192, 5);
            card.Controls.Add(progress);

            yes = new ResetButton(true);
            yes.Name = "ConfirmReset";
            yes.Text = "Redefinir";
            yes.TabIndex = 1;
            yes.SetBounds(218, 301, 174, 44);
            yes.Click += delegate
            {
                if (confirm == null) StartReset(reset);
                else confirm(this);
            };
            card.Controls.Add(yes);
            no = new ResetButton(false);
            no.Name = "CancelReset";
            no.Text = "Cancelar";
            no.TabIndex = 0;
            no.SetBounds(32, 301, 174, 44);
            no.DialogResult = DialogResult.Cancel;
            no.Click += delegate { Close(); };
            card.Controls.Add(no);
            CancelButton = no;
            AcceptButton = no;
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (busy) e.Cancel = true; };
            Shown += delegate { no.Focus(); };
        }

        void StartReset(Func<ResetResult> operation)
        {
            if (busy) return;
            busy = true;
            closeButton.Enabled = false;
            yes.Visible = no.Visible = false;
            warning.Hide();
            heading.Text = "Redefinindo o AnyDesk…";
            body.Text = "Mantenha o AnyDesk fechado até a limpeza terminar.";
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
                ShowNotice("Erro durante o reset", e.Error.Message);
            };
            task.RunWorkerAsync();
        }

        void ShowResult(ResetResult result)
        {
            if (result.ErrorCount > 0)
            {
                string details = String.Join("\r\n", result.Errors);
                string summary = result.Found == 0 ? "A limpeza não pôde ser iniciada." : "Parte do conteúdo pode ter sido apagada.";
                ShowNotice("Redefinição incompleta", summary + "\r\n\r\n" + details +
                    (result.ErrorCount > result.Errors.Count ? "\r\n… e outros erros." : "") +
                    "\r\n\r\nFeche completamente o AnyDesk e tente novamente.");
            }
            else if (result.Found == 0)
                ShowNotice("Nenhuma pasta encontrada", "As pastas do AnyDesk não foram encontradas neste computador.");
            else
                ShowSuccessAnimation();
        }

        void ShowNotice(string title, string message)
        {
            heading.Text = title;
            body.Hide();
            int detailsHeight = no.Top - body.Top - 16;
            bool scrolling = TextRenderer.MeasureText(message, body.Font, new Size(body.Width - 16, Int32.MaxValue),
                TextFormatFlags.WordBreak).Height > detailsHeight;
            var details = new TextBox
            {
                AccessibleName = "Detalhes da redefinição",
                Multiline = true,
                ReadOnly = true,
                ScrollBars = scrolling ? ScrollBars.Vertical : ScrollBars.None,
                TextAlign = scrolling ? HorizontalAlignment.Left : HorizontalAlignment.Center,
                BorderStyle = BorderStyle.None,
                BackColor = card.BackColor,
                ForeColor = ResetTheme.SecondaryInk,
                Text = message
            };
            details.SetBounds(body.Left, body.Top, body.Width, detailsHeight);
            card.Controls.Add(details);
            no.Text = "Fechar";
            no.Left = (card.ClientSize.Width - no.Width) / 2;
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
