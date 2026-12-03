// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.Runtime.InteropServices;

namespace Wonder.Infrastructure;

internal static class LinuxFileIdentity
{
    // Linux UAPI <linux/stat.h>. The statx layout is fixed across 32- and 64-bit architectures.
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Statx
    {
        [FieldOffset(0)] internal uint Mask;
        [FieldOffset(32)] internal ulong Inode;
        [FieldOffset(80)] internal long BirthSeconds;
        [FieldOffset(88)] internal uint BirthNanoseconds;
        [FieldOffset(136)] internal uint DeviceMajor;
        [FieldOffset(140)] internal uint DeviceMinor;
    }

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int Stat(int directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, out Statx info);

    internal static string? Read(string path)
    {
        if (!OperatingSystem.IsLinux()) return null;
        const uint inode = 0x100, birth = 0x800;
        try
        {
            if (Stat(-100, path, 0x100, inode | birth, out var info) != 0 || (info.Mask & inode) == 0) return null;
            var id = $"{info.DeviceMajor:x}:{info.DeviceMinor:x}:{info.Inode:x}";
            return (info.Mask & birth) == 0 ? id : $"{id}:{info.BirthSeconds:x}:{info.BirthNanoseconds:x}";
        }
        catch (EntryPointNotFoundException) { return null; }
    }
}
