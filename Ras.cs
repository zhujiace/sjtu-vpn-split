using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Campus {
    internal sealed class Session {
        internal IntPtr Handle;
        internal bool Connected;
        internal bool Exists { get { return Handle != IntPtr.Zero; } }
        internal TimeSpan? Elapsed;
    }

    // The system dialogs own the EAP credential exchange. No user name or secret
    // is passed to the application. Windows SDK Ras.h and RasDlg.h use pack(4).
    internal static class Ras {
        internal const string Profile = "SJTU 学生 VPN（分流）";
        internal const string Host = "stu.vpn.sjtu.edu.cn";
        internal static readonly string Book = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Network\Connections\Pbk\rasphone.pbk");
        [StructLayout(LayoutKind.Sequential, Pack=4, CharSet=CharSet.Unicode)]
        private struct Entry {
            public int Size;
            public IntPtr Handle;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=257)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=17)] public string DeviceType;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=129)] public string Device;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)] public string Phonebook;
            public uint SubEntry;
            public Guid EntryId;
            public uint Flags;
            public long Luid;
            public Guid Correlation;
        }
        [StructLayout(LayoutKind.Sequential, Pack=4)]
        private struct Dialog {
            public int Size;
            public IntPtr Owner;
            public uint Flags;
            public int X, Y;
            public uint SubEntry, Error;
            public UIntPtr Reserved1, Reserved2;
        }
        // RASCONNSTATUSW includes two RASTUNNELENDPOINT values. We only use
        // the state fields (we don't need the remote IP or device names).
        [StructLayout(LayoutKind.Explicit, Size=608)]
        private struct Status {
            [FieldOffset(0)] public int Size;
            [FieldOffset(4)] public uint State;
            [FieldOffset(8)] public uint Error;
            [FieldOffset(604)] public uint SubState;
        }
        [StructLayout(LayoutKind.Explicit, Size=60)]
        private struct Stats {
            [FieldOffset(0)] public int Size;
            [FieldOffset(56)] public uint Milliseconds;
        }

        [DllImport("rasapi32.dll", ExactSpelling=true)]
        private static extern uint RasEnumConnectionsW(IntPtr buffer, ref int bytes, out int count);
        [DllImport("rasapi32.dll", ExactSpelling=true)]
        private static extern uint RasGetConnectStatusW(IntPtr handle, ref Status status);
        [DllImport("rasapi32.dll", ExactSpelling=true)]
        private static extern uint RasGetConnectionStatistics(IntPtr handle, ref Stats stats);
        [DllImport("rasapi32.dll", ExactSpelling=true)]
        private static extern uint RasHangUpW(IntPtr handle);
        [DllImport("rasapi32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        private static extern uint RasGetErrorStringW(uint error, StringBuilder text, int max);
        [DllImport("rasdlg.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        private static extern bool RasDialDlgW(string book, string entry, string number, ref Dialog dialog);
        private static Exception Error(uint code) {
            var text = new StringBuilder(1024);
            string msg = RasGetErrorStringW(code,text,text.Capacity)==0 ? text.ToString().Trim() : "请检查网络后重试。";
            return new InvalidOperationException("Windows VPN 错误 " + code + "  " + msg);
        }
        internal static Session Read() {
            int size = Marshal.SizeOf(typeof(Entry)), bytes = 2*size, count;
            for (int attempt=0; attempt<4; attempt++) {
                int allocated = bytes;
                var buffer=Marshal.AllocHGlobal(allocated);
                try {
                    Marshal.WriteInt32(buffer, size);
                    uint rc = RasEnumConnectionsW(buffer,ref bytes,out count);
                    if (rc==603) continue;
                    if (rc!=0) throw Error(rc);
                    for (int i=0; i<count && i<allocated/size; ++i) {
                        var row=(Entry)Marshal.PtrToStructure(IntPtr.Add(buffer,i*size),typeof(Entry));
                        if (!String.Equals(row.Name,Profile,StringComparison.OrdinalIgnoreCase)) continue;
                        if (!String.Equals(row.Phonebook,Book,StringComparison.OrdinalIgnoreCase) ||
                            (row.Flags & 1)!=0 || (row.Flags & 12)==4)
                            throw new InvalidOperationException("检测到同名的其他 VPN 连接，已暂停操作。");
                        var state=new Status { Size=Marshal.SizeOf(typeof(Status)) };
                        rc=RasGetConnectStatusW(row.Handle,ref state);
                        if (rc==6 || (rc==0 && state.State==0x2001)) continue;
                        if (rc!=0) throw Error(rc);
                        var result=new Session { Handle=row.Handle, Connected=state.State==0x2000 && state.SubState!=2 };
                        var stats=new Stats { Size=Marshal.SizeOf(typeof(Stats)) };
                        if (result.Connected && RasGetConnectionStatistics(row.Handle,ref stats)==0)
                            result.Elapsed=TimeSpan.FromMilliseconds(stats.Milliseconds);
                        return result;
                    }
                    return new Session();
                } finally { Marshal.FreeHGlobal(buffer); }
            }
            throw new InvalidOperationException("Windows 正在更新网络连接，请稍后刷新。");
        }
        internal static bool Dial(IntPtr owner) {
            if (!File.Exists(Book)) throw new InvalidOperationException("找不到当前用户的 Windows VPN 配置。");
            if (Read().Exists) throw new InvalidOperationException("交大 VPN 已开始连接，请稍后刷新。");
            var d = new Dialog { Size=Marshal.SizeOf(typeof(Dialog)), Owner=owner };
            bool ok=RasDialDlgW(Book,Profile,null,ref d);
            if (!ok && d.Error!=0 && d.Error!=1223 && d.Error!=631) throw Error(d.Error);
            return ok;
        }
        internal static void Disconnect(IntPtr expected) {
            var s=Read();
            if (!s.Exists) return;
            if (s.Handle!=expected) throw new InvalidOperationException("连接已变化，请确认当前状态后重试。");
            uint rc=RasHangUpW(s.Handle);
            if (rc==6) return;
            if (rc!=0) throw Error(rc);
            for (int i=0;i<60;i++) {
                Thread.Sleep(200);
                var status = new Status { Size=Marshal.SizeOf(typeof(Status)) };
                if (RasGetConnectStatusW(s.Handle,ref status)==6) return;
            }
            if (Read().Handle==expected) throw new InvalidOperationException("Windows 还在断开连接，请稍后刷新。");
        }
    }
}
