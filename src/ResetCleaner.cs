using System;
using System.Collections.Generic;
using System.IO;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ResetAnyDesk
{
    public static class ResetCleaner
    {
        internal static ResetResult CleanAvailableFolders(string roaming, string common)
        {
            var paths = new List<string>(2);
            var result = new ResetResult();
            if (String.IsNullOrEmpty(roaming)) result.AddError(String.Format(I18n.Get("MissingPath"), "%APPDATA%"));
            else paths.Add(roaming);
            if (String.IsNullOrEmpty(common)) result.AddError(String.Format(I18n.Get("MissingPath"), "%ProgramData%"));
            else paths.Add(common);
            return paths.Count == 0 ? result : Clean(paths.ToArray(), result);
        }

        public static ResetResult Clean(string[] targets)
        {
            return Clean(targets, new ResetResult());
        }

        static ResetResult Clean(string[] targets, ResetResult result)
        {
            List<string> paths = new List<string>();
            // Reject an invalid batch before deleting anything.
            try
            {
                if (targets == null || targets.Length == 0)
                    throw new ArgumentException(I18n.Get("NoTarget"));
                foreach (string target in targets)
                {
                    // A fully qualified Windows root starts with a drive and separator or a UNC share.
                    if (String.IsNullOrWhiteSpace(target) || Path.GetPathRoot(target).Length < 3)
                        throw new ArgumentException(I18n.Get("AbsolutePath"));
                    string path = Path.GetFullPath(target).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (!String.Equals(Path.GetFileName(path), "AnyDesk", StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException(I18n.Get("AnyDeskOnly"));
                    paths.Add(path);
                }
            }
            catch (Exception ex)
            {
                result.AddError(String.Format(I18n.Get("InvalidPath"), ex.Message));
                return result;
            }

            foreach (string path in paths)
            {
                List<DirectoryLease> leases = new List<DirectoryLease>();
                try
                {
                    FileAttributes attributes;
                    try { attributes = File.GetAttributes(path); }
                    catch (DirectoryNotFoundException) { continue; }
                    catch (FileNotFoundException) { continue; }
                    if ((attributes & FileAttributes.Directory) == 0)
                        throw new IOException(I18n.Get("NotFolder"));
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                        throw new IOException(I18n.Get("RootLink"));
                    Stack<string> ancestors = new Stack<string>();
                    for (DirectoryInfo parent = new DirectoryInfo(path); parent != null; parent = parent.Parent)
                        ancestors.Push(parent.FullName);
                    while (ancestors.Count > 0) leases.Add(DirectoryLease.Open(ancestors.Pop()));
                    result.Found++;
                    ClearDirectory(path, result);
                    if (Directory.EnumerateFileSystemEntries(path).Any())
                        result.AddError(path + ": " + I18n.Get("Remaining"));
                }
                catch (Exception ex) { result.AddError(path + ": " + ex.Message); }
                finally { for (int i = leases.Count - 1; i >= 0; i--) leases[i].Dispose(); }
            }
            return result;
        }

        static void ClearDirectory(string path, ResetResult result)
        {
            string[] entries;
            try { entries = Directory.GetFileSystemEntries(path); }
            catch (Exception ex) { result.AddError(path + ": " + ex.Message); return; }
            foreach (string entry in entries)
            {
                try
                {
                    FileAttributes attributes = File.GetAttributes(entry);
                    bool directory = (attributes & FileAttributes.Directory) != 0;
                    // Delete links themselves; never enumerate their targets.
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        if (directory) Directory.Delete(entry, false);
                        else File.Delete(entry);
                        continue;
                    }
                    if (directory)
                    {
                        using (DirectoryLease lease = DirectoryLease.Open(entry))
                        {
                            ClearDirectory(entry, result);
                            if ((attributes & FileAttributes.ReadOnly) != 0)
                                File.SetAttributes(entry, attributes & ~FileAttributes.ReadOnly);
                        }
                    }
                    if (!directory && (attributes & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(entry, attributes & ~FileAttributes.ReadOnly);
                    if (directory) Directory.Delete(entry, false);
                    else File.Delete(entry);
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                catch (Exception ex) { result.AddError(entry + ": " + ex.Message); }
            }
        }
    }

    // Keep checked directories from being replaced with junctions during traversal.
    internal sealed class DirectoryLease : IDisposable
    {
        readonly SafeFileHandle handle;
        DirectoryLease(SafeFileHandle handle) { this.handle = handle; }
        [StructLayout(LayoutKind.Sequential)]
        struct FileInfo
        {
            public FileAttributes Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
            public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfo info);
        internal static DirectoryLease Open(string path)
        {
            SafeFileHandle handle = CreateFile(path, 0x81, 1, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
            try
            {
                if (handle.IsInvalid) throw new IOException(path + ": " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
                FileInfo info;
                if (!GetFileInformationByHandle(handle, out info)) throw new Win32Exception(Marshal.GetLastWin32Error());
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || (info.Attributes & FileAttributes.Directory) == 0)
                    throw new IOException(I18n.Get("Redirected"));
                return new DirectoryLease(handle);
            }
            catch { handle.Dispose(); throw; }
        }
        public void Dispose() { handle.Dispose(); }
    }
}
