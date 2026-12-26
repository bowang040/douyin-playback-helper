using System;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace DouyinPlayback
{
    internal sealed class TcpStatistics : IDisposable
    {
        private const int Data = 1, Path = 3;
        private readonly byte[] data = new byte[96], path = new byte[160], enabled = new byte[1];
        private readonly IntPtr row = Marshal.AllocHGlobal(52);

        [DllImport("iphlpapi.dll")]
        private static extern uint SetPerTcpConnectionEStats(IntPtr row, int type, byte[] value, uint ver, uint size, uint offset);
        [DllImport("iphlpapi.dll")]
        private static extern uint SetPerTcp6ConnectionEStats(IntPtr row, int type, byte[] value, uint ver, uint size, uint offset);
        [DllImport("iphlpapi.dll")]
        private static extern uint GetPerTcpConnectionEStats(IntPtr row, int type, [Out] byte[] rw, uint rwVer,
            uint rwSize, IntPtr ros, uint rosVer, uint rosSize, [Out] byte[] rod, uint rodVer, uint rodSize);
        [DllImport("iphlpapi.dll")]
        private static extern uint GetPerTcp6ConnectionEStats(IntPtr row, int type, [Out] byte[] rw, uint rwVer,
            uint rwSize, IntPtr ros, uint rosVer, uint rosSize, [Out] byte[] rod, uint rodVer, uint rodSize);

        public bool TrySample(TcpRow connection, out ulong received, out uint latency, out uint retransmitted)
        {
            received = 0;
            latency = retransmitted = 0;
            bool ipv6 = connection.Local.AddressFamily == AddressFamily.InterNetworkV6;
            FillRow(connection, ipv6);
            if (!Read(Data, data, ipv6) || !Read(Path, path, ipv6)) return false;
            // SDK 的 DATA_ROD_v0 為 96 位元組，PATH_ROD_v0 為 40 個 ULONG。
            received = BitConverter.ToUInt64(data, 16);
            latency = BitConverter.ToUInt32(path, 27 * 4);
            retransmitted = BitConverter.ToUInt32(path, 5 * 4);
            return true;
        }

        private void FillRow(TcpRow connection, bool ipv6)
        {
            // ESTATS 使用 MIB_TCP(6)ROW，欄位順序與 IPv6 PID 表不同。
            Marshal.WriteInt32(row, 0, connection.State);
            byte[] local = connection.Local.GetAddressBytes(), remote = connection.Remote.GetAddressBytes();
            Marshal.Copy(local, 0, IntPtr.Add(row, 4), local.Length);
            if (ipv6)
            {
                Marshal.WriteInt32(row, 20, unchecked((int)connection.Local.ScopeId));
                Marshal.WriteInt32(row, 24, (int)connection.LocalPortRaw);
                Marshal.Copy(remote, 0, IntPtr.Add(row, 28), remote.Length);
                Marshal.WriteInt32(row, 44, unchecked((int)connection.Remote.ScopeId));
                Marshal.WriteInt32(row, 48, (int)connection.RemotePortRaw);
            }
            else
            {
                Marshal.WriteInt32(row, 8, (int)connection.LocalPortRaw);
                Marshal.Copy(remote, 0, IntPtr.Add(row, 12), remote.Length);
                Marshal.WriteInt32(row, 16, (int)connection.RemotePortRaw);
            }
        }

        private bool Read(int type, byte[] counters, bool ipv6)
        {
            if (ReadCounters(type, counters, ipv6)) return true;
            enabled[0] = 1;
            uint result = ipv6 ? SetPerTcp6ConnectionEStats(row, type, enabled, 0, 1, 0) :
                SetPerTcpConnectionEStats(row, type, enabled, 0, 1, 0);
            return result == 0 && ReadCounters(type, counters, ipv6);
        }

        private bool ReadCounters(int type, byte[] counters, bool ipv6)
        {
            enabled[0] = 0;
            uint result = ipv6
                ? GetPerTcp6ConnectionEStats(row, type, enabled, 0, 1, IntPtr.Zero, 0, 0, counters, 0, (uint)counters.Length)
                : GetPerTcpConnectionEStats(row, type, enabled, 0, 1, IntPtr.Zero, 0, 0, counters, 0, (uint)counters.Length);
            return result == 0 && enabled[0] == 1;
        }

        public void Dispose() { Marshal.FreeHGlobal(row); }
    }
}
