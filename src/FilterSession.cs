using System;
using System.Net;
using System.Runtime.InteropServices;

namespace DouyinPlayback
{
    internal sealed class FilterSession : IDisposable
    {
        private static readonly Guid Connect4 = new Guid("c38d57d1-05a7-4c33-904f-7fbceee60e82");
        private static readonly Guid Connect6 = new Guid("4a72393b-319f-44bc-84c3-ba54dcb3b6b4");
        private static readonly Guid AppId = new Guid("d78e1e87-8644-4ea5-9437-d809ecefc971");
        private static readonly Guid Address = new Guid("b235ae9a-1d64-49b8-a44c-5ff3d9095045");
        private static readonly Guid Protocol = new Guid("3971ef2b-623e-4f9a-8cb1-6e79b806b9a7");
        private static readonly Guid Port = new Guid("c35a604d-d22b-4e1a-91b4-68f674ee674b");
        private IntPtr engine, appBlob;
        private readonly Guid sublayer = Guid.NewGuid();

        public FilterSession(string douyinPath)
        {
            if (!WindowsTcp.ValidPath(douyinPath)) throw new ArgumentException("douyin.exe");
            // 動態工作階段結束時由 Windows 回收規則，包含程序意外結束的情形。
            var session = new Session { Flags = 1, Wait = 1000 };
            Check(FwpmEngineOpen0(null, 10, IntPtr.Zero, ref session, out engine), "FwpmEngineOpen0");
            try
            {
                Check(FwpmGetAppIdFromFileName0(douyinPath, out appBlob), "FwpmGetAppIdFromFileName0");
                var layer = new Sublayer { Key = sublayer, Weight = 0x7000,
                    Display = new DisplayData { Name = "Douyin Playback - temporary routes" } };
                Check(FwpmSubLayerAdd0(engine, ref layer, IntPtr.Zero), "FwpmSubLayerAdd0");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public ulong Block(IPEndPoint endpoint)
        {
            if (endpoint.Port != 443 || !WindowsTcp.IsPublic(endpoint.Address))
                throw new ArgumentException("Expected public TCP 443 endpoint.");
            byte[] bytes = endpoint.Address.GetAddressBytes();
            bool ipv6 = bytes.Length == 16;
            int size = Marshal.SizeOf(typeof(Condition));
            IntPtr conditions = Marshal.AllocHGlobal(size * 4);
            IntPtr ipv6Buffer = IntPtr.Zero;
            try
            {
                Value address;
                if (ipv6)
                {
                    ipv6Buffer = Marshal.AllocHGlobal(16);
                    Marshal.Copy(bytes, 0, ipv6Buffer, bytes.Length);
                    address = new Value { Type = 11, Data = ipv6Buffer };
                }
                else
                {
                    uint hostOrder = ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) |
                        ((uint)bytes[2] << 8) | bytes[3];
                    address = new Value { Type = 3, Data = new IntPtr((long)hostOrder) };
                }
                var checks = new[] {
                    new Condition { Key = AppId, Value = new Value { Type = 12, Data = appBlob } },
                    new Condition { Key = Address, Value = address },
                    new Condition { Key = Protocol, Value = new Value { Type = 1, Data = new IntPtr(6) } },
                    new Condition { Key = Port, Value = new Value { Type = 2, Data = new IntPtr(endpoint.Port) } }
                };
                for (int i = 0; i < checks.Length; i++)
                    Marshal.StructureToPtr(checks[i], IntPtr.Add(conditions, size * i), false);
                var filter = new Filter {
                    Key = Guid.NewGuid(), Display = new DisplayData { Name = "Douyin Playback - avoid " + endpoint },
                    Layer = ipv6 ? Connect6 : Connect4, Sublayer = sublayer, Count = (uint)checks.Length,
                    Conditions = conditions, Action = new FilterAction { Type = 0x1001 }
                };
                ulong id;
                Check(FwpmFilterAdd0(engine, ref filter, IntPtr.Zero, out id), "FwpmFilterAdd0");
                // 查回剛加入的規則，再讓監看畫面顯示封鎖成功。
                IntPtr installed = IntPtr.Zero;
                uint check = FwpmFilterGetById0(engine, id, out installed);
                if (installed != IntPtr.Zero) FwpmFreeMemory0(ref installed);
                if (check != 0)
                {
                    FwpmFilterDeleteById0(engine, id);
                    Check(check, "FwpmFilterGetById0");
                }
                return id;
            }
            finally
            {
                Marshal.FreeHGlobal(conditions);
                if (ipv6Buffer != IntPtr.Zero) Marshal.FreeHGlobal(ipv6Buffer);
            }
        }

        public void Unblock(ulong id)
        {
            uint result = FwpmFilterDeleteById0(engine, id);
            if (result != 0x80320003) Check(result, "FwpmFilterDeleteById0");
        }

        public void Dispose()
        {
            if (engine != IntPtr.Zero) { FwpmEngineClose0(engine); engine = IntPtr.Zero; }
            if (appBlob != IntPtr.Zero) FwpmFreeMemory0(ref appBlob);
        }

        private static void Check(uint result, string name)
        {
            if (result != 0) throw new InvalidOperationException(name + " (0x" + result.ToString("X8") + ")");
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DisplayData { public string Name, Description; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Blob { public uint Size; public IntPtr Data; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Session {
            public Guid Key; public DisplayData Display; public uint Flags, Wait, ProcessId;
            public IntPtr Sid; public string UserName; public int Kernel;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Sublayer {
            public Guid Key; public DisplayData Display; public uint Flags; public IntPtr Provider;
            public Blob ProviderData; public ushort Weight;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Value { public uint Type; public IntPtr Data; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Condition { public Guid Key; public uint Match; public Value Value; }
        [StructLayout(LayoutKind.Sequential)]
        private struct FilterAction { public uint Type; public Guid Key; }
        [StructLayout(LayoutKind.Explicit, Size = 16)]
        private struct FilterContext {
            [FieldOffset(0)] public ulong Raw;
            [FieldOffset(0)] public Guid Key;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Filter {
            public Guid Key; public DisplayData Display; public uint Flags; public IntPtr Provider;
            public Blob ProviderData; public Guid Layer, Sublayer; public Value Weight; public uint Count;
            public IntPtr Conditions; public FilterAction Action; public FilterContext Context;
            public IntPtr Reserved; public ulong Id; public Value EffectiveWeight;
        }

        [DllImport("fwpuclnt.dll", CharSet = CharSet.Unicode)]
        private static extern uint FwpmEngineOpen0(string server, uint auth, IntPtr identity, ref Session session, out IntPtr engine);
        [DllImport("fwpuclnt.dll")]
        private static extern uint FwpmEngineClose0(IntPtr engine);
        [DllImport("fwpuclnt.dll", CharSet = CharSet.Unicode)]
        private static extern uint FwpmGetAppIdFromFileName0(string name, out IntPtr appId);
        [DllImport("fwpuclnt.dll")]
        private static extern void FwpmFreeMemory0(ref IntPtr memory);
        [DllImport("fwpuclnt.dll")]
        private static extern uint FwpmSubLayerAdd0(IntPtr engine, ref Sublayer layer, IntPtr security);
        [DllImport("fwpuclnt.dll")]
        private static extern uint FwpmFilterAdd0(IntPtr engine, ref Filter filter, IntPtr security, out ulong id);
        [DllImport("fwpuclnt.dll")]
        private static extern uint FwpmFilterDeleteById0(IntPtr engine, ulong id);
        [DllImport("fwpuclnt.dll")]
        private static extern uint FwpmFilterGetById0(IntPtr engine, ulong id, out IntPtr filter);
    }
}
