using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace ResetAnyDesk
{
    internal sealed class ElevationChannel : IDisposable
    {
        const int ReplyTimeoutMilliseconds = 2 * 60 * 1000;
        readonly NamedPipeServerStream server;
        internal readonly string Name = "ResetAnyDesk." + Guid.NewGuid().ToString("N");
        internal ElevationChannel()
        {
            PipeSecurity security = new PipeSecurity();
            security.SetAccessRuleProtection(true, false);
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                security.AddAccessRule(new PipeAccessRule(identity.User, PipeAccessRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                PipeAccessRights.FullControl, AccessControlType.Allow));
            server = new NamedPipeServerStream(Name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous, 0, 0, security);
        }
        internal ResetResult Send(string roaming, int expectedProcessId, int replyTimeout = ReplyTimeoutMilliseconds)
        {
            IAsyncResult pending = server.BeginWaitForConnection(null, null);
            using (WaitHandle wait = pending.AsyncWaitHandle)
            {
                if (!wait.WaitOne(30000)) throw new TimeoutException("A execução elevada não iniciou a comunicação.");
                server.EndWaitForConnection(pending);
            }
            uint processId;
            if (!GetNamedPipeClientProcessId(server.SafePipeHandle, out processId) || processId != expectedProcessId)
                throw new IOException("Não foi possível validar a execução elevada.");

            var reply = Task.Run(() => Exchange(roaming));
            using (var deadline = new CancellationTokenSource())
            {
                var delay = Task.Delay(replyTimeout, deadline.Token);
                if (Task.WhenAny(reply, delay).GetAwaiter().GetResult() == reply)
                {
                    deadline.Cancel();
                    return reply.GetAwaiter().GetResult();
                }
            }

            server.Dispose();
            reply.ContinueWith(task => task.Exception.Handle(error => true),
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
            throw new TimeoutException("Não foi possível confirmar o resultado da limpeza a tempo. Ela pode continuar em segundo plano. Aguarde antes de tentar de novo.");
        }

        ResetResult Exchange(string roaming)
        {
            try
            {
                using (var writer = new BinaryWriter(server, Encoding.UTF8, true)) writer.Write(roaming);
                using (var reader = new BinaryReader(server, Encoding.UTF8, true))
                {
                    if (!reader.ReadBoolean()) throw new InvalidOperationException(reader.ReadString());
                    var result = new ResetResult
                    {
                        Found = reader.ReadInt32(),
                        ErrorCount = reader.ReadInt32()
                    };
                    int details = Math.Min(result.ErrorCount, ResetResult.MaxErrorDetails);
                    for (int i = 0; i < details; i++) result.Errors.Add(reader.ReadString());
                    return result;
                }
            }
            catch (IOException ex)
            {
                throw new IOException("Não foi possível confirmar o resultado da limpeza.", ex);
            }
        }
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint processId);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);
        internal static void Run(string name, int timeout, Func<string, ResetResult> reset)
        {
            if (!name.StartsWith("ResetAnyDesk.", StringComparison.Ordinal) || name.IndexOf('\\') >= 0)
                throw new ArgumentException("Comando interno inválido. Abra o programa sem parâmetros.");
            using (var client = new NamedPipeClientStream(".", name, PipeDirection.InOut,
                PipeOptions.None, TokenImpersonationLevel.Identification))
            {
                client.Connect(timeout);
                uint processId;
                if (!GetNamedPipeServerProcessId(client.SafePipeHandle, out processId))
                    throw new IOException("Não foi possível validar o programa que solicitou o reset.");
                using (Process initiator = Process.GetProcessById((int)processId))
                {
                    if (!String.Equals(Path.GetFullPath(initiator.MainModule.FileName), Path.GetFullPath(Application.ExecutablePath), StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Solicitação de reset não reconhecida. Abra o programa sem parâmetros.");
                }
                string roaming;
                using (var reader = new BinaryReader(client, Encoding.UTF8, true)) roaming = reader.ReadString();

                using (var writer = new BinaryWriter(client, Encoding.UTF8, true))
                {
                    ResetResult result;
                    try { result = reset(roaming); }
                    catch (Exception ex)
                    {
                        writer.Write(false);
                        writer.Write(ex.Message);
                        return;
                    }
                    writer.Write(true);
                    writer.Write(result.Found);
                    writer.Write(result.ErrorCount);
                    foreach (string error in result.Errors) writer.Write(error);
                }
            }
        }
        public void Dispose() { server.Dispose(); }
    }
}
