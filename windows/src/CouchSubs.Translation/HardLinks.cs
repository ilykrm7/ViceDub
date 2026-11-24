// SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CouchSubs.Translation;

/// <summary>NTFS sabit bağlantıları: aynı dosyanın iki adı, diskte tek kopya.</summary>
internal static class HardLinks
{
    /// <summary><paramref name="link"/> adıyla <paramref name="existing"/>'e bağlantı kurar; aynı sürücüde değilse false.</summary>
    public static bool Create(string link, string existing) => CreateHardLink(link, existing, IntPtr.Zero);

    /// <summary>İki yol diskteki aynı dosyayı mı gösteriyor (aynı birim ve dosya numarası).</summary>
    public static bool SameFile(string first, string second)
    {
        if (!File.Exists(first) || !File.Exists(second)) return false;
        return Identity(first) is { } a && Identity(second) is { } b && a == b;
    }

    private static (uint Volume, uint High, uint Low)? Identity(string path)
    {
        using var handle = CreateFile(path, 0, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);
        if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var info)) return null;
        return (info.VolumeSerialNumber, info.FileIndexHigh, info.FileIndexLow);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint FileAttributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime, LastAccessTime, LastWriteTime;
        public uint VolumeSerialNumber, FileSizeHigh, FileSizeLow, NumberOfLinks, FileIndexHigh, FileIndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string lpFileName, uint dwDesiredAccess, FileShare dwShareMode, IntPtr lpSecurityAttributes,
                                                    FileMode dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle hFile, out FileInformation lpFileInformation);
}
