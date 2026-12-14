using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using ManualResetEventSlim = System.Threading.ManualResetEventSlim;
using ResetAnyDesk;

internal static class UiSmokeTests
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--channel-test")
        {
            ElevationChannel.Run(args[1], 5000, path =>
            {
                var result = new ResetResult { Found = 1 };
                result.AddError(path);
                for (int i = 0; i < 5; i++) result.AddError("Falha simulada");
                return result;
            });
            return 0;
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        bool refused = false;
        try { ElevationChannel.Run("ResetAnyDesk.invalid-test", 25, path => new ResetResult()); }
        catch (TimeoutException) { refused = true; }
        if (!refused) throw new Exception("Execucao interna sem iniciador nao foi recusada.");
        Console.WriteLine("PASS comando interno sem iniciador e recusado sem limpar arquivos.");
        string root = Path.Combine(args[0], "cancel", "AnyDesk");
        Directory.CreateDirectory(root);
        string sentinel = Path.Combine(root, "keep.conf");
        File.WriteAllText(sentinel, "preservar");
        using (var channel = new ElevationChannel())
        using (var worker = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--channel-test " + channel.Name)
        {
            UseShellExecute = false,
            CreateNoWindow = true
        }))
        {
            ResetResult received = channel.Send(root, worker.Id);
            worker.WaitForExit();
            if (worker.ExitCode != 0 || received.Found != 1 ||
                received.ErrorCount != 6 || received.Errors.Count != 5 || received.Errors[0] != root)
                throw new Exception("O canal nao preservou o caminho ou o resultado.");
        }
        Console.WriteLine("PASS canal entre processos preserva o caminho e devolve o resultado.");
        using (var channel = new ElevationChannel())
        using (var process = Process.GetCurrentProcess())
        {
            const string failure = "Falha simulada";
            var worker = System.Threading.Tasks.Task.Factory.StartNew(delegate
            {
                ElevationChannel.Run(channel.Name, 5000, path => { throw new InvalidOperationException(failure); });
            });
            bool reported = false;
            try { channel.Send(root, process.Id); }
            catch (InvalidOperationException ex) { reported = ex.Message == failure; }
            worker.Wait();
            if (!reported) throw new Exception("A falha do processo de limpeza nao foi reportada.");
        }
        Console.WriteLine("PASS canal devolve a falha da limpeza para a janela original.");
        using (var channel = new ElevationChannel())
        using (var process = Process.GetCurrentProcess())
        using (var received = new ManualResetEventSlim())
        using (var release = new ManualResetEventSlim())
        {
            var worker = System.Threading.Tasks.Task.Factory.StartNew(delegate
            {
                try
                {
                    ElevationChannel.Run(channel.Name, 5000, path =>
                    {
                        received.Set();
                        release.Wait(5000);
                        return new ResetResult();
                    });
                }
                catch (IOException) { }
            });
            bool timedOut = false;
            try { channel.Send(root, process.Id, 1000); }
            catch (TimeoutException ex) { timedOut = ex.Message.Contains("resultado"); }
            finally
            {
                release.Set();
                worker.Wait();
            }
            if (!received.IsSet || !timedOut) throw new Exception("O canal deve limitar a espera pela resposta.");
        }
        Console.WriteLine("PASS pausa na resposta elevada retorna resultado desconhecido.");
        bool cancelled = false;
        using (ResetForm form = FrontendPreview.CreateWindow())
        {
            form.Shown += delegate {
                CheckButtonEdges(CheckBorderless(form));
                Button cancel = (Button)form.Controls.Find("CancelReset", true)[0];
                Button confirm = (Button)form.Controls.Find("ConfirmReset", true)[0];
                CheckButtonEdges(cancel);
                CheckButtonEdges(confirm);
                Capture(form, Path.Combine(args[0], "confirmation.png"));
                cancel.PerformClick();
                cancelled = true;
            };
            Application.Run(form);
        }
        if (!cancelled || File.ReadAllText(sentinel) != "preservar") {
            Console.WriteLine("FAIL cancelamento alterou o arquivo."); return 1;
        }
        Console.WriteLine("PASS abertura e clique em Cancelar encerram sem apagar arquivos.");

        bool closedByUser = false;
        int frames = 0;
        using (ResetForm form = FrontendPreview.CreateWindow())
        using (Timer capture = new Timer { Interval = 3700 })
        using (Timer watchdog = new Timer { Interval = 8000 })
        {
            Control card = form.Controls["ResetCard"];
            Control animation = null;
            IntPtr originalHandle = IntPtr.Zero;
            Rectangle originalBounds = Rectangle.Empty;
            string originalTitle = null;
            Button closeButton = null;
            form.Shown += delegate
            {
                Control previewLabel = card.Controls["PreviewLabel"];
                if (previewLabel == null || !previewLabel.Visible || previewLabel.Text != "Prévia")
                    throw new Exception("A prévia deve estar identificada dentro da janela.");
                closeButton = CheckBorderless(form);
                originalHandle = form.Handle;
                originalBounds = form.Bounds;
                originalTitle = form.Text;
                Button confirm = (Button)form.Controls.Find("ConfirmReset", true)[0];
                watchdog.Start();
                confirm.PerformClick();
                bool progressVisible = false;
                foreach (Control control in card.Controls)
                    if (control is ResetProgress && control.Visible) progressVisible = true;
                if (confirm.Visible || !progressVisible || closeButton.Enabled)
                    throw new Exception("Redefinir deve iniciar o progresso na mesma janela.");
                Capture(form, Path.Combine(args[0], "progress.png"));
            };
            card.ControlAdded += delegate(object sender, ControlEventArgs e)
            {
                if (!(e.Control is SuccessAnimation)) return;
                if (!closeButton.Visible || !closeButton.Enabled || e.Control.FindForm() != form || form.Handle != originalHandle ||
                    form.Bounds != originalBounds || form.Text != originalTitle)
                    throw new Exception("O checkmark deve aparecer na janela original com seu botao de fechar.");
                int visible = 0;
                foreach (Control control in card.Controls)
                {
                    if (!control.Visible) continue;
                    if (control == closeButton) continue;
                    visible++;
                    if (control.AccessibleName != "Reset concluído" || control is PictureBox)
                        throw new Exception("A tela de sucesso deve mostrar apenas a animacao vetorial.");
                    animation = control;
                    control.Paint += delegate { frames++; };
                }
                if (visible != 1)
                    throw new Exception("A tela de sucesso deve mostrar apenas a animacao.");
                capture.Start();
            };
            capture.Tick += delegate
            {
                capture.Stop();
                if (animation.Bounds.IntersectsWith(closeButton.Bounds))
                    throw new Exception("O checkmark deve deixar o botão Fechar livre.");
                CheckShape(animation);
                Capture(form, Path.Combine(args[0], "success.png"));
                closedByUser = true;
                closeButton.PerformClick();
            };
            watchdog.Tick += delegate { throw new Exception("A previa nao concluiu no tempo esperado."); };
            Application.Run(form);
        }
        if (!closedByUser || frames < 15)
            throw new Exception("A animacao deve permanecer visivel ate o usuario fechar a janela.");
        if (File.ReadAllText(sentinel) != "preservar")
            throw new Exception("A previa alterou o arquivo de controle.");
        Console.WriteLine("PASS previa percorre o fluxo de sucesso sem apagar arquivos ({0} pinturas).", frames);

        const string errorMessage = "Falha simulada";
        bool noticed = false;
        using (var form = new ResetForm(() => { throw new InvalidOperationException(errorMessage); }))
        using (var watchdog = new Timer { Interval = 4000 })
        {
            form.Shown += delegate
            {
                watchdog.Start();
                ((Button)form.Controls.Find("ConfirmReset", true)[0]).PerformClick();
            };
            form.Controls["ResetCard"].ControlAdded += delegate(object sender, ControlEventArgs e)
            {
                TextBox details = e.Control as TextBox;
                if (details == null || !details.ReadOnly || details.Text != errorMessage)
                    throw new Exception("O aviso deve manter o erro legivel na janela original.");
                form.BeginInvoke(new Action(delegate
                {
                    Capture(form, Path.Combine(args[0], "error.png"));
                    Button close = (Button)form.Controls.Find("CancelReset", true)[0];
                    if (!close.Visible || close.Text != "Fechar") throw new Exception("O aviso deve oferecer Fechar.");
                    noticed = true;
                    close.PerformClick();
                }));
            };
            watchdog.Tick += delegate { throw new Exception("O aviso de erro nao apareceu."); };
            Application.Run(form);
        }
        if (!noticed) throw new Exception("O aviso de erro nao foi testado.");
        Console.WriteLine("PASS o aviso de erro aparece na mesma janela e pode ser fechado.");
        return 0;
    }

    static void Capture(Form form, string file)
    {
        using (var bitmap = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
            bitmap.Save(file, System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    static Button CheckBorderless(Form form)
    {
        if (form.FormBorderStyle != FormBorderStyle.None || form.Size != form.ClientSize ||
            form.Region == null || form.Region.IsVisible(0, 0))
            throw new Exception("A janela deve abrir sem moldura e com cantos arredondados.");
        var buttons = form.Controls.Find("CloseWindow", true);
        Button close = buttons.Length == 1 ? buttons[0] as Button : null;
        if (close == null || !close.Visible || !close.Enabled || close.AccessibleName != "Fechar")
            throw new Exception("A janela sem moldura deve oferecer um botão Fechar acessível.");
        return close;
    }

    static void CheckButtonEdges(Button button)
    {
        using (var bitmap = new Bitmap(button.Width, button.Height))
        {
            button.DrawToBitmap(bitmap, button.ClientRectangle);
            int background = button.Parent.BackColor.ToArgb();
            for (int y = 0; y < bitmap.Height; y++)
                if (bitmap.GetPixel(0, y).ToArgb() != background || bitmap.GetPixel(bitmap.Width - 1, y).ToArgb() != background)
                    throw new Exception("A borda do botão deve se integrar ao fundo do cartão: " + button.Text);
            for (int x = 0; x < bitmap.Width; x++)
                if (bitmap.GetPixel(x, 0).ToArgb() != background || bitmap.GetPixel(x, bitmap.Height - 1).ToArgb() != background)
                    throw new Exception("A borda do botão deve se integrar ao fundo do cartão: " + button.Text);
        }
    }

    static void CheckShape(Control animation)
    {
        using (var bitmap = new Bitmap(animation.Width, animation.Height))
        {
            animation.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
            Rectangle green = Rectangle.Empty;
            for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
            {
                Color pixel = bitmap.GetPixel(x, y);
                if (pixel.G > pixel.R + 40 && pixel.G > pixel.B + 40)
                {
                    var point = new Rectangle(x, y, 1, 1);
                    green = green.IsEmpty ? point : Rectangle.Union(green, point);
                }
            }
            if (green.Width < Math.Min(bitmap.Width, bitmap.Height) / 3 || Math.Abs(green.Width - green.Height) > 2 ||
                Math.Abs(green.Left + green.Right - bitmap.Width) > bitmap.Width / 30 ||
                Math.Abs(green.Top + green.Bottom - bitmap.Height) > bitmap.Height / 30)
                throw new Exception("O selo animado deve aparecer redondo e centralizado.");
        }
    }
}
