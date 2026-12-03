using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.ServiceProcess;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Reset AnyDesk")]
[assembly: System.Reflection.AssemblyDescription("Limpeza das configurações locais do AnyDesk")]
[assembly: System.Reflection.AssemblyProduct("Reset AnyDesk")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace ResetAnyDesk
{
    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--reset")
            {
                try
                {
                    if (!IsAdministrator()) return 1;
                    ElevationChannel.Run(args[1], 5000, CleanAnyDesk);
                    return 0;
                }
                catch { return 1; }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                if (args.Length != 0)
                    throw new ArgumentException("Abra o executável com um duplo clique, sem parâmetros.");
                string roaming = GetAnyDeskPath(Environment.SpecialFolder.ApplicationData);
                Application.Run(new ResetForm(
                    () => CleanAnyDesk(roaming),
                    form => form.ConfirmWithElevation(roaming)));
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Reset AnyDesk — erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        static ResetResult CleanAnyDesk(string roaming)
        {
            if (AnyDeskIsRunning())
                throw new InvalidOperationException("O AnyDesk ainda está em execução. Feche-o completamente, incluindo o serviço do Windows, e execute este programa novamente. Nenhum arquivo foi apagado.");
            return ResetCleaner.CleanAvailableFolders(roaming, GetAnyDeskPath(Environment.SpecialFolder.CommonApplicationData));
        }

        static string GetAnyDeskPath(Environment.SpecialFolder folder)
        {
            string root = Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);
            return root.Length == 0 ? String.Empty : Path.Combine(root, "AnyDesk");
        }

        internal static bool IsAdministrator()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }

        static bool AnyDeskIsRunning()
        {
            foreach (Process process in Process.GetProcesses())
            {
                using (process)
                {
                    try
                    {
                        if (process.ProcessName.StartsWith("AnyDesk", StringComparison.OrdinalIgnoreCase)) return true;
                    }
                    catch (InvalidOperationException) { } // Process exited during enumeration.
                }
            }
            foreach (ServiceController service in ServiceController.GetServices())
            {
                using (service)
                {
                    if ((service.ServiceName.IndexOf("AnyDesk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        service.DisplayName.IndexOf("AnyDesk", StringComparison.OrdinalIgnoreCase) >= 0) &&
                        service.Status != ServiceControllerStatus.Stopped) return true;
                }
            }
            return false;
        }
    }

    internal sealed partial class ResetForm
    {
        internal void ConfirmWithElevation(string roaming)
        {
            if (Program.IsAdministrator()) { StartReset(reset); return; }
            ElevationChannel channel = null;
            Process elevated = null;
            try
            {
                channel = new ElevationChannel();
                // Keep the initiating user's roaming path even if UAC uses another account.
                ProcessStartInfo start = new ProcessStartInfo(Application.ExecutablePath);
                start.UseShellExecute = true;
                start.Verb = "runas";
                start.Arguments = "--reset " + channel.Name;
                elevated = Process.Start(start);
                if (elevated == null) throw new InvalidOperationException("O Windows não iniciou a limpeza.");
                StartReset(delegate
                {
                    using (channel)
                    using (elevated)
                        return channel.Send(roaming, elevated.Id);
                });
            }
            catch (Win32Exception ex)
            {
                if (channel != null) channel.Dispose();
                if (elevated != null) elevated.Dispose();
                MessageBox.Show(this, ex.NativeErrorCode == 1223
                    ? "Permissão de administrador cancelada. Nenhum arquivo foi apagado."
                    : "Não foi possível iniciar a limpeza: " + ex.Message,
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                if (channel != null) channel.Dispose();
                if (elevated != null) elevated.Dispose();
                MessageBox.Show(this, "Não foi possível iniciar a limpeza: " + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
