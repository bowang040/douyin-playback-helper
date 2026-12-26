using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace DouyinPlayback
{
    internal sealed class TcpRow
    {
        public IPAddress Local, Remote;
        public uint LocalPortRaw, RemotePortRaw;
        public int ProcessId, State;
        public int RemotePort { get { return Port(RemotePortRaw); } }
        public int LocalPort { get { return Port(LocalPortRaw); } }
        public IPEndPoint Endpoint
        {
            get { return new IPEndPoint(Remote.IsIPv4MappedToIPv6 ? Remote.MapToIPv4() : Remote, RemotePort); }
        }
        private static int Port(uint raw) { return ((int)raw & 255) * 256 + ((int)(raw >> 8) & 255); }
    }

    internal static class WindowsTcp
    {
        [DllImport("iphlpapi.dll")]
        private static extern uint GetExtendedTcpTable(IntPtr table, ref int size,
            bool order, int family, int tableClass, uint reserved);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageName(IntPtr process, uint flags,
            System.Text.StringBuilder name, ref int length);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        public static string ProcessPath(int pid)
        {
            // 用有限查詢權限辨識程式路徑，也支援 32 位元抖音。
            IntPtr handle = OpenProcess(0x1000, false, pid);
            if (handle == IntPtr.Zero) return null;
            try
            {
                var buffer = new System.Text.StringBuilder(32768);
                int length = buffer.Capacity;
                return QueryFullProcessImageName(handle, 0, buffer, ref length) ? buffer.ToString() : null;
            }
            finally { CloseHandle(handle); }
        }

        public static string[] FindDouyin()
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var process in Process.GetProcessesByName("douyin"))
                using (process)
                {
                    string path = ProcessPath(process.Id);
                    if (ValidPath(path)) paths.Add(path);
                }
            foreach (var folder in new[] { Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData })
            {
                string root = Environment.GetFolderPath(folder);
                if (String.IsNullOrEmpty(root)) continue;
                foreach (string subfolder in new[] { @"ByteDance\douyin", @"douyin", @"Programs\douyin" })
                {
                    string path = Path.Combine(root, subfolder, "douyin.exe");
                    if (ValidPath(path)) paths.Add(path);
                }
            }
            return paths.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public static bool ValidPath(string path)
        {
            return !String.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path) &&
                String.Equals(Path.GetFileName(path), "douyin.exe", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(path);
        }

        public static HashSet<int> ProcessIds(string path)
        {
            var pids = new HashSet<int>();
            foreach (var process in Process.GetProcessesByName("douyin"))
                using (process)
                    if (String.Equals(ProcessPath(process.Id), path, StringComparison.OrdinalIgnoreCase))
                        pids.Add(process.Id);
            return pids;
        }

        public static List<TcpRow> Read()
        {
            var rows = new List<TcpRow>();
            ReadFamily(false, rows);
            ReadFamily(true, rows);
            return rows;
        }

        private static void ReadFamily(bool ipv6, List<TcpRow> rows)
        {
            int size = 0;
            int family = ipv6 ? 23 : 2;
            const int ownerPidAll = 5;
            const uint insufficientBuffer = 122;
            uint result = GetExtendedTcpTable(IntPtr.Zero, ref size, false, family, ownerPidAll, 0);
            for (int attempt = 0; result == insufficientBuffer && attempt < 5; attempt++)
            {
                int allocated = size;
                IntPtr table = Marshal.AllocHGlobal(allocated);
                try
                {
                    result = GetExtendedTcpTable(table, ref size, false, family, ownerPidAll, 0);
                    if (result != 0) continue;
                    int count = Marshal.ReadInt32(table);
                    int rowSize = ipv6 ? 56 : 24;
                    if (count < 0 || count > (allocated - 4) / rowSize)
                        throw new InvalidOperationException("Unexpected TCP table size.");
                    for (int index = 0; index < count; index++)
                        rows.Add(ParseRow(IntPtr.Add(table, 4 + index * rowSize), ipv6));
                    return;
                }
                finally { Marshal.FreeHGlobal(table); }
            }
            if (result != 0) throw new Win32Exception((int)result, "GetExtendedTcpTable");
        }

        private static TcpRow ParseRow(IntPtr row, bool ipv6)
        {
            if (ipv6)
                return new TcpRow {
                    Local = ReadAddress(row, 0, 16, U32(row, 16)),
                    Remote = ReadAddress(row, 24, 16, U32(row, 40)),
                    LocalPortRaw = U32(row, 20), RemotePortRaw = U32(row, 44),
                    State = Marshal.ReadInt32(row, 48), ProcessId = Marshal.ReadInt32(row, 52)
                };
            return new TcpRow {
                Local = ReadAddress(row, 4, 4, 0), Remote = ReadAddress(row, 12, 4, 0),
                LocalPortRaw = U32(row, 8), RemotePortRaw = U32(row, 16),
                State = Marshal.ReadInt32(row), ProcessId = Marshal.ReadInt32(row, 20)
            };
        }

        private static uint U32(IntPtr row, int offset) { return unchecked((uint)Marshal.ReadInt32(row, offset)); }

        private static IPAddress ReadAddress(IntPtr pointer, int offset, int length, uint scope)
        {
            var bytes = new byte[length];
            Marshal.Copy(IntPtr.Add(pointer, offset), bytes, 0, length);
            return length == 16 ? new IPAddress(bytes, scope) : new IPAddress(bytes);
        }

        public static bool IsPublic(IPAddress address)
        {
            if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
            byte[] bytes = address.GetAddressBytes();
            int a = bytes[0], b = bytes[1], c = bytes[2];
            if (bytes.Length == 16)
                return (a & 0xe0) == 0x20 && !(a == 0x20 && b == 1 && bytes[2] == 0x0d && bytes[3] == 0xb8);
            return a > 0 && a < 224 && a != 10 && a != 127 &&
                !(a == 100 && b >= 64 && b <= 127) && !(a == 169 && b == 254) &&
                !(a == 172 && b >= 16 && b <= 31) && !(a == 192 && (b == 168 ||
                (b == 0 && (c == 0 || c == 2)) || (b == 88 && c == 99))) &&
                !(a == 198 && (b == 18 || b == 19 || (b == 51 && c == 100))) &&
                !(a == 203 && b == 0 && c == 113);
        }
    }
}
