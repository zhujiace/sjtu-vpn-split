using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;
using System.ComponentModel;
using System.Threading;

namespace Campus {
    internal sealed class Snapshot {
        internal string Adapter, Gateway;
        internal int Ready, Stale, Configured, Active;
        internal bool Disconnected, MissingProfile;
        internal bool NeedsSetup { get { return MissingProfile || Configured!=Routing.Networks.Length; } }
        internal bool NeedsRoutes { get { return Ready!=2 || Stale!=0; } }
    }
    internal static class Network {
        internal static Stream Resource(string name) {
            return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        }
        internal static Snapshot Inspect(bool apply=false) {
            using(var provider=new Provider()) return Routing.Scan(provider,apply);
        }
        internal static Snapshot Configure() {
            if (Ras.Read().Exists) throw new InvalidOperationException("交大 VPN 正在使用，请断开后重试。");
            using (var provider=new Provider()) {
                Setup.Ensure(provider);
                return Routing.Scan(provider,false);
            }
        }
        private static bool Admin {
            get { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
        }
        internal static int Worker() {
            try {
                if (!Admin || Ras.Read().Exists) return 11;
                using (var gate=new Mutex(false,@"Local\SjtuSplitRouteWorker-9EB43C")) {
                    try { if (!gate.WaitOne(0)) return 12; } catch (AbandonedMutexException) {}
                    try { return Inspect(true).NeedsRoutes?13:0; }
                    finally { gate.ReleaseMutex(); }
                }
            } catch (RollbackException) { return 15; }
            catch { return 14; }
        }
        internal static Snapshot Prepare(IntPtr parent) {
            if (Ras.Read().Exists) throw new InvalidOperationException("交大 VPN 已开始连接，请稍后刷新。");
            int status;
            try {
                if (Admin) status=Worker();
                else {
                    var info=new ProcessStartInfo {
                        FileName=Assembly.GetExecutingAssembly().Location,
                        WorkingDirectory=Environment.SystemDirectory,
                        Arguments="--prepare-routes",
                        Verb="runas", UseShellExecute=true, ErrorDialog=false, ErrorDialogParentHandle=parent
                    };
                    using (var process=Process.Start(info)) { process.WaitForExit(); status=process.ExitCode; }
                }
            } catch (Win32Exception ex) {
                if (ex.NativeErrorCode==1223) throw new OperationCanceledException("已取消管理员授权，未发起 VPN 连接。");
                throw;
            }
            if (status==11) throw new InvalidOperationException("请确认当前用户已授权，且交大 VPN 已断开。");
            if (status==12) throw new InvalidOperationException("另一个窗口正在设置路由，请稍后再试。");
            if (status==15) throw new InvalidOperationException("未能完全恢复两条临时路由。请重启电脑后再连接。");
            var s=Inspect();
            if (status!=0 || s.NeedsRoutes) throw new InvalidOperationException("入口路由未设置成功，请确认网络和管理员权限后重试。");
            return s;
        }
    }
}
