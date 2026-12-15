using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using ManualResetEventSlim = System.Threading.ManualResetEventSlim;
using Thread = System.Threading.Thread;
using ResetAnyDesk;

internal static class UiSmokeTests
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--startup-language")
        {
            CheckStartupLanguage(args[1], args[2]);
            return 0;
        }

        I18n.English = false;
        if (args.Length == 2 && args[0] == "--channel-test")
        {
            ElevationChannel.Run(args[1], 5000, path =>
            {
                var result = new ResetResult { Found = 1 };
                result.AddError(path);
                for (int i = 0; i < 5; i++) result.AddError(I18n.Get("ResetError"));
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
        I18n.English = true;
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
                received.ErrorCount != 6 || received.Errors.Count != 5 || received.Errors[0] != root ||
                received.Errors[1] != "Reset failed")
                throw new Exception("O canal nao preservou o caminho, o idioma ou o resultado.");
        }
        I18n.English = false;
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
                Control card = form.Controls["ResetCard"];
                foreach (Screen screen in Screen.AllScreens)
                {
                    form.Location = screen.WorkingArea.Location;
                    ((Button)card.Controls["LanguageBR"]).PerformClick();
                    if (!screen.WorkingArea.Contains(form.Bounds))
                        throw new Exception("Janela fora da área útil de " + screen.DeviceName);
                    CheckLayout(card);
                    Console.WriteLine("PASS janela em {0} com área útil {1}.", screen.DeviceName, screen.WorkingArea);
                }
                ((Button)card.Controls["LanguageUK"]).PerformClick();
                if (card.Controls["Heading"].Text != "Reset AnyDesk?" || confirm.Text != "Reset" ||
                    cancel.Text != "Cancel" || card.Controls["CloseWindow"].AccessibleName != "Close" ||
                    card.Controls["PreviewLabel"].Text != "Preview")
                    throw new Exception("A troca para inglês não atualizou a janela.");
                CheckLayouts(form, args[0], "UK");
                form.MaximumSize = new Size(1024, 768);
                form.FitContent(new Size(3840, 2080), 288);
                CheckLayout(card);
                form.MaximumSize = Size.Empty;
                Console.WriteLine("PASS layout em 288 DPI com tamanho da janela limitado a 1024 x 768.");
                ((Button)card.Controls["LanguageBR"]).PerformClick();
                if (card.Controls["Heading"].Text != "Redefinir o AnyDesk?" || confirm.Text != "Redefinir" ||
                    cancel.Text != "Cancelar" || card.Controls["PreviewLabel"].Text != "Prévia")
                    throw new Exception("A troca para português não atualizou a janela.");
                CheckLayouts(form, args[0], "BR");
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
                CheckLayout(form.Controls["ResetCard"]);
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

        CheckError(args[0], false, "Falha simulada");
        CheckError(args[0], true, @"C:\AnyDesk\" + new string('W', 240) + ".conf");
        Console.WriteLine("PASS os avisos de erro aparecem na mesma janela e podem ser fechados.");
        return 0;
    }

    static void CheckStartupLanguage(string culture, string expected)
    {
        bool english = expected == "UK";
        Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo(english ? "pt-BR" : "en-GB");
        using (var form = new ResetForm(() => new ResetResult()))
        {
            Control card = form.Controls["ResetCard"];
            if (card.Controls["LanguageBR"].ForeColor != (english ? ResetTheme.Ink : Color.White) ||
                card.Controls["LanguageUK"].ForeColor != (english ? Color.White : ResetTheme.Ink) ||
                card.Controls["ConfirmReset"].Text != (english ? "Reset" : "Redefinir"))
                throw new Exception("Idioma inicial incorreto para " + culture + ": esperado " + expected + ".");
        }
        Console.WriteLine("PASS idioma inicial {0}: {1}.", culture, expected);
    }

    static void CheckError(string output, bool english, string errorMessage)
    {
        bool noticed = false;
        using (var form = new ResetForm(() => { throw new InvalidOperationException(errorMessage); }))
        using (var watchdog = new Timer { Interval = 4000 })
        {
            form.Shown += delegate
            {
                watchdog.Start();
                ((Button)form.Controls.Find(english ? "LanguageUK" : "LanguageBR", true)[0]).PerformClick();
                ((Button)form.Controls.Find("ConfirmReset", true)[0]).PerformClick();
                if (english && form.Controls["ResetCard"].Controls["Heading"].Text != "Resetting AnyDesk…")
                    throw new Exception("O progresso deve usar o idioma selecionado.");
                CheckLayout(form.Controls["ResetCard"]);
            };
            form.Controls["ResetCard"].ControlAdded += delegate(object sender, ControlEventArgs e)
            {
                TextBox details = e.Control as TextBox;
                if (details == null || !details.ReadOnly || details.Text != errorMessage)
                    throw new Exception("O aviso deve manter o erro legivel na janela original.");
                form.BeginInvoke(new Action(delegate
                {
                    if (english)
                    {
                        form.FitContent(new Size(640, 320), 192);
                        if (details.ScrollBars != ScrollBars.Vertical || details.AccessibleName != "Reset details" ||
                            form.Controls["ResetCard"].Controls["Heading"].Text != "Reset failed")
                            throw new Exception("Aviso incorreto: " + details.AccessibleName + ", " + details.ScrollBars +
                                ", linhas: " + (details.GetLineFromCharIndex(details.TextLength) + 1) +
                                ", altura: " + details.Height + ", fonte: " + details.Font.Height);
                    }
                    CheckLayout(form.Controls["ResetCard"]);
                    Capture(form, Path.Combine(output, english ? "error-UK.png" : "error.png"));
                    Button close = (Button)form.Controls.Find("CancelReset", true)[0];
                    if (!close.Visible || close.Text != (english ? "Close" : "Fechar"))
                        throw new Exception("O aviso deve oferecer Fechar.");
                    noticed = true;
                    close.PerformClick();
                }));
            };
            watchdog.Tick += delegate { throw new Exception("O aviso de erro nao apareceu."); };
            Application.Run(form);
        }
        if (!noticed) throw new Exception("O aviso de erro nao foi testado.");
    }

    static void CheckLayouts(ResetForm form, string output, string language)
    {
        foreach (int dpi in new[] { 96, 120, 144, 168, 192, 240, 288 })
        foreach (Size area in new[] { new Size(3840, 2080), new Size(800, 540), new Size(360, 640), new Size(640, 320) })
        {
            form.FitContent(area, dpi);
            if (form.Width > area.Width || form.Height > area.Height)
                throw new Exception("A janela não cabe na área de trabalho " + area + " a " + dpi + " DPI.");
            CheckLayout(form.Controls["ResetCard"]);
            if (dpi == 144)
                Capture(form, Path.Combine(output, language + "-" + area.Width + ".png"));
        }
        Console.WriteLine("PASS {0} em 28 combinações de área útil e DPI.", language);
    }

    static void CheckLayout(Control container)
    {
        foreach (Control item in container.Controls)
        {
            if (!item.Visible) continue;
            if (!container.ClientRectangle.Contains(item.Bounds))
                throw new Exception("Controle fora da janela: " + item + " " + item.Bounds +
                    " em " + container.ClientRectangle);
            foreach (Control other in container.Controls)
                if (other != item && other.Visible && item.Bounds.IntersectsWith(other.Bounds))
                    throw new Exception("Sobreposição: " + item + " / " + other);
            if (item is Label || item is Button)
            {
                Size needed = TextRenderer.MeasureText(item.Text, item.Font, new Size(item.Width, Int32.MaxValue),
                    item is Label ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine);
                if (needed.Height > item.Height || needed.Width > item.Width)
                    throw new Exception("Texto cortado: " + item.Text + " " + needed + " em " + item.Size);
            }
            CheckLayout(item);
        }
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
