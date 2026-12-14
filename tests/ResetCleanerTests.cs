using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using ResetAnyDesk;

internal static class ResetCleanerTests
{
    static int failures;
    static string workspace;
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    static void Assert(bool value, string message) { if (!value) throw new Exception(message); }
    static void Test(string name, Action action)
    {
        try { action(); Console.WriteLine("PASS " + name); }
        catch (Exception ex) { failures++; Console.WriteLine("FAIL " + name + ": " + ex.Message); }
    }
    static string Root(string name)
    {
        string path = Path.Combine(workspace, name, "AnyDesk");
        Directory.CreateDirectory(path);
        return path;
    }
    static void Empty(string path)
    {
        Assert(Directory.Exists(path), "A pasta principal foi apagada.");
        Assert(Directory.GetFileSystemEntries(path).Length == 0, "Sobrou conteúdo.");
    }
    static int Main(string[] args)
    {
        workspace = args[0];
        Test("duas pastas, subpastas e nomes especiais", delegate {
            string a = Root("both-user"), b = Root("both-machine");
            Directory.CreateDirectory(Path.Combine(a, "sub", "nível 2"));
            File.WriteAllText(Path.Combine(a, "sub", "nível 2", "[arquivo].conf"), "teste");
            File.WriteAllText(Path.Combine(b, "service.conf"), "teste");
            ResetResult r = ResetCleaner.Clean(new string[] { a, b });
            Assert(r.Found == 2 && r.Errors.Count == 0, "Resultado incorreto. " + String.Join(" | ", r.Errors.ToArray())); Empty(a); Empty(b);
        });
        Test("somente a primeira pasta", delegate {
            string a = Root("only-first"); File.WriteAllText(Path.Combine(a, "user.conf"), "teste");
            ResetResult r = ResetCleaner.Clean(new string[] { a, Path.Combine(workspace, "missing-first", "AnyDesk") });
            Assert(r.Found == 1 && r.ErrorCount == 0, "Resultado incorreto."); Empty(a);
        });
        Test("somente a segunda pasta", delegate {
            string b = Root("only-second"); File.WriteAllText(Path.Combine(b, "service.conf"), "teste");
            ResetResult r = ResetCleaner.Clean(new string[] { Path.Combine(workspace, "missing-second", "AnyDesk"), b });
            Assert(r.Found == 1 && r.ErrorCount == 0, "Resultado incorreto."); Empty(b);
        });
        Test("nenhuma pasta", delegate {
            ResetResult r = ResetCleaner.Clean(new string[] { Path.Combine(workspace, "missing-a", "AnyDesk"), Path.Combine(workspace, "missing-b", "AnyDesk") });
            Assert(r.Found == 0 && r.ErrorCount == 0, "Resultado incorreto.");
        });
        Test("localização indisponível não bloqueia a outra pasta", delegate {
            string common = Root("available-common");
            File.WriteAllText(Path.Combine(common, "service.conf"), "teste");
            ResetResult result = ResetCleaner.CleanAvailableFolders(String.Empty, common);
            Assert(result.Found == 1 && result.ErrorCount == 1 && result.Errors[0].Contains("%APPDATA%"),
                "A pasta disponível deve ser limpa e a localização indisponível deve ser informada.");
            Empty(common);
        });
        Test("duas localizações indisponíveis são reportadas", delegate {
            ResetResult result = ResetCleaner.CleanAvailableFolders(String.Empty, String.Empty);
            Assert(result.Found == 0 && result.ErrorCount == 2, "A ausência de localização deve ser informada.");
        });
        Test("ocultos e somente leitura", delegate {
            string a = Root("attributes"), file = Path.Combine(a, "oculto.conf");
            File.WriteAllText(file, "teste"); File.SetAttributes(file, FileAttributes.Hidden | FileAttributes.ReadOnly | FileAttributes.System);
            string sub = Path.Combine(a, "somente-leitura"); Directory.CreateDirectory(sub);
            File.WriteAllText(Path.Combine(sub, "file"), "teste"); File.SetAttributes(sub, FileAttributes.ReadOnly);
            ResetResult r = ResetCleaner.Clean(new string[] { a });
            Assert(r.Errors.Count == 0, "Falha com atributos. " + String.Join(" | ", r.Errors.ToArray())); Empty(a);
        });
        Test("arquivo bloqueado não impede a outra pasta", delegate {
            string a = Root("locked"), b = Root("after-locked"), file = Path.Combine(a, "locked.conf");
            File.WriteAllText(file, "teste"); File.WriteAllText(Path.Combine(b, "service.conf"), "teste");
            using (FileStream held = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
                ResetResult r = ResetCleaner.Clean(new string[] { a, b });
                Assert(r.Errors.Count > 0 && File.Exists(file), "Falha não relatada."); Empty(b);
            }
        });
        Test("limita os detalhes e preserva a falha de localização", delegate {
            string root = Root("error-limit");
            var locked = new List<FileStream>();
            try
            {
                for (int i = 0; i < 6; i++)
                    locked.Add(File.Open(Path.Combine(root, i + ".conf"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None));
                ResetResult result = ResetCleaner.CleanAvailableFolders(String.Empty, root);
                Assert(result.Errors.Count == 5, "O resultado deve guardar só cinco detalhes.");
                Assert(result.ErrorCount == 8, "O total deve incluir seis arquivos bloqueados, a pasta ocupada e a localização.");
                Assert(result.Errors[0].Contains("%APPDATA%"), "O limite de detalhes não deve ocultar a localização indisponível.");
            }
            finally
            {
                foreach (FileStream file in locked) file.Dispose();
            }
        });
        Test("junction interna removida sem apagar destino", delegate {
            string a = Path.Combine(workspace, "nested-link", "AnyDesk");
            ResetResult r = ResetCleaner.Clean(new string[] { a });
            Assert(r.Errors.Count == 0, "Falha removendo link."); Empty(a);
            Assert(File.ReadAllText(Path.Combine(workspace, "outside", "keep.txt")) == "preservar", "Destino externo alterado.");
        });
        Test("raiz junction rejeitada sem apagar destino", delegate {
            ResetResult r = ResetCleaner.Clean(new string[] { Path.Combine(workspace, "root-link", "AnyDesk") });
            Assert(r.Errors.Count > 0, "Raiz redirecionada aceita.");
            Assert(File.Exists(Path.Combine(workspace, "outside", "keep.txt")), "Destino externo alterado.");
        });
        Test("ancestral junction rejeitado sem apagar destino", delegate {
            ResetResult r = ResetCleaner.Clean(new string[] { Path.Combine(workspace, "ancestor-link", "AnyDesk") });
            Assert(r.Errors.Count > 0, "Ancestral redirecionado aceito.");
            Assert(File.Exists(Path.Combine(workspace, "outside", "AnyDesk", "keep.txt")), "Destino externo alterado.");
        });
        Test("caminho inválido rejeita lote antes de apagar", delegate {
            string a = Root("validation"); File.WriteAllText(Path.Combine(a, "keep.conf"), "preservar");
            ResetResult r = ResetCleaner.Clean(new string[] { a, workspace });
            Assert(r.Errors.Count > 0 && File.Exists(Path.Combine(a, "keep.conf")), "Validação ocorreu depois da exclusão.");
        });
        Test("caminhos dependentes do diretório atual são recusados", delegate {
            string first = Root("absolute-target"), relative = Root("relative-target");
            string keep = Path.Combine(first, "keep.conf");
            File.WriteAllText(keep, "preservar");
            string current = Directory.GetCurrentDirectory();
            string drive = Path.GetPathRoot(relative).Substring(0, 2);
            try
            {
                Directory.SetCurrentDirectory(Path.GetDirectoryName(relative));
                foreach (string target in new string[] { drive + "AnyDesk", relative.Substring(2) })
                {
                    ResetResult result = ResetCleaner.Clean(new string[] { first, target });
                    Assert(result.Found == 0 && result.ErrorCount == 1 && File.Exists(keep),
                        "O lote deve rejeitar caminhos que dependem do diretório atual.");
                }
            }
            finally { Directory.SetCurrentDirectory(current); }
        });
        Test("pasta em uso pela limpeza nao pode ser substituida", delegate {
            string a = Root("lease"), moved = a + "-moved";
            bool blocked = false;
            using (DirectoryLease lease = DirectoryLease.Open(a)) {
                try { Directory.Move(a, moved); } catch (IOException) { blocked = true; }
            }
            Assert(blocked && Directory.Exists(a), "Pasta pôde ser trocada durante a limpeza. blocked=" + blocked + ", exists=" + Directory.Exists(a));
            Directory.Move(a, moved);
            Assert(Directory.Exists(moved), "O bloqueio nao foi liberado.");
        });
        Test("bloqueia escrita de dados do diretorio durante a limpeza", delegate {
            string a = Root("write-lease");
            using (SafeFileHandle baseline = CreateFile(a, 2, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero))
                Assert(!baseline.IsInvalid, "Fixture nao permite testar escrita no diretorio.");
            using (DirectoryLease lease = DirectoryLease.Open(a))
            using (SafeFileHandle writer = CreateFile(a, 2, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero))
                Assert(writer.IsInvalid && Marshal.GetLastWin32Error() == 32, "Escrita concorrente nao foi bloqueada.");
        });
        Console.WriteLine(failures == 0 ? "16 testes passaram." : failures + " teste(s) falharam.");
        return failures == 0 ? 0 : 1;
    }
}
