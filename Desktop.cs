using System;
using System.Reflection;
using System.Diagnostics;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Shell;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows.Shapes;
using System.Windows.Automation;

[assembly: AssemblyTitle("交大 VPN")]
[assembly: AssemblyProduct("交大 VPN · 校园分流连接工具")]
[assembly: AssemblyDescription("个人 Windows IKEv2 连接工具")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Campus {
    internal class Services {
        internal virtual Session Read() { return Ras.Read(); }
        internal virtual Snapshot Inspect() { return Network.Inspect(); }
        internal virtual Preferences GetRules() { return Preferences.Read(Preferences.FileName); }
        internal virtual void SaveRules(string[] selected,bool reset) { Network.SaveRules(selected,reset); }
        internal virtual Snapshot Configure() { return Network.Configure(); }
        internal virtual Snapshot Prepare(IntPtr owner) { return Network.Prepare(owner); }
        internal virtual bool Dial(IntPtr owner) { return Ras.Dial(owner); }
        internal virtual void Disconnect(IntPtr handle) { Ras.Disconnect(handle); }
    }
    internal sealed partial class Desktop {
        private readonly Services service;
        internal readonly Window View;
        private readonly Button primary,refresh;
        private readonly TextBlock title,caption,description,buttonText,gateway,direct,campus;
        private readonly Ellipse dot,halo;
        private readonly RotateTransform spin;
        private readonly DispatcherTimer timer=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
        private Session session;
        private Snapshot net;
        private string notice="",networkError="",statusError="",phase="";
        private bool busy,checking,polling,closed,warning;
        private int ticks;
        private DateTime recheck=DateTime.MaxValue;
        private DateTime? since;
        private T El<T>(string key) where T:class { return (T)View.FindName(key); }
        private static Brush Color(string hex) { return (Brush)new BrushConverter().ConvertFromString(hex); }
        private static string Short(string text) { return text.Replace("\r"," ").Replace("\n"," ").Trim(); }
        internal Desktop(Services source) {
            service=source;
            using (var stream=Network.Resource("Window.xaml")) View=(Window)XamlReader.Load(stream);
            var work=SystemParameters.WorkArea;
            double scale=Math.Min(1,Math.Min((work.Height-12)/View.Height,(work.Width-12)/View.Width));
            if (scale>0 && scale<1) { View.Height*=scale; View.Width*=scale; }
            WindowChrome.SetWindowChrome(View,new WindowChrome { CaptionHeight=0, CornerRadius=new CornerRadius(0),
                ResizeBorderThickness=new Thickness(0), GlassFrameThickness=new Thickness(0), UseAeroCaptionButtons=false });
            var logo=Art.Mark();
            View.Icon=logo;
            El<Image>("Scenery").Source=Art.Landscape();
            El<Image>("Logo").Source=logo;
            El<Grid>("DragArea").MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e) {
                if(e.LeftButton==MouseButtonState.Pressed) View.DragMove();
            };
            El<Button>("Minimize").Click+=delegate { View.WindowState=WindowState.Minimized; };
            El<Button>("Quit").Click+=delegate { View.Close(); };
            primary=El<Button>("Action"); refresh=El<Button>("Refresh");
            title=El<TextBlock>("Headline"); caption=El<TextBlock>("Subtitle");
            description=El<TextBlock>("Info"); buttonText=El<TextBlock>("ActionText");
            gateway=El<TextBlock>("Gateway"); direct=El<TextBlock>("Direct"); campus=El<TextBlock>("Campus");
            El<TextBlock>("Endpoint").Text=Ras.Host;
            BindEditor();
            dot=El<Ellipse>("Dot"); halo=El<Ellipse>("Halo");
            spin=(RotateTransform)El<Path>("RefreshIcon").RenderTransform;
            primary.Click+=async delegate { await Act(); };
            refresh.Click+=async delegate { await Refresh(true); };
            View.Closing+=delegate(object s,CancelEventArgs e) {
                if(busy) { e.Cancel=true; View.WindowState=WindowState.Minimized; }
            };
            View.Closed+=delegate {
                closed=true; timer.Stop(); NetworkChange.NetworkAddressChanged-=OnAddressChange;
            };
            View.Loaded+=async delegate {
                NetworkChange.NetworkAddressChanged+=OnAddressChange;
                timer.Tick+=async delegate { await Tick(); };
                timer.Start();
                await Refresh(false);
            };
        }
        private void OnAddressChange(object sender,EventArgs e) {
            if (!closed && !View.Dispatcher.HasShutdownStarted)
                View.Dispatcher.BeginInvoke(new Action(delegate { CheckLater(2); }));
        }
        private void CheckLater(int seconds) { recheck=DateTime.UtcNow.AddSeconds(seconds); }
        private void SetSession(Session next) {
            bool changed=session==null || next.Handle!=session.Handle || next.Connected!=session.Connected;
            if (changed) { notice=""; warning=false; }
            session=next;
            statusError="";
            since=next.Elapsed.HasValue ? (DateTime?)DateTime.UtcNow.Subtract(next.Elapsed.Value) : null;
        }
        private void UpdateCaption() {
            bool online=session!=null && session.Connected;
            if (busy || phase.Length!=0 || statusError.Length!=0) {
                caption.Text="SJTU  ·  IKEv2";
            } else if (online && since.HasValue) {
                TimeSpan t=DateTime.UtcNow-since.Value;
                if (t.TotalSeconds<0) t=TimeSpan.Zero;
                caption.Text=String.Format("连接时长   {0:00}:{1:00}:{2:00}",(int)t.TotalHours,t.Minutes,t.Seconds);
            } else caption.Text="学生 VPN   ·   IKEv2 分流";
        }
        private void Paint() {
            bool known=session!=null && statusError=="";
            bool online=known && session.Connected;
            bool exists=known && session.Exists;
            title.Text=phase!=""?phase:!known?(statusError==""?"正在检查连接":"状态暂不可用"):
                online?"已连接校园网":exists?"正在建立连接":"未连接校园网";
            dot.Fill=halo.Fill=Color(busy||!known||checking && !online?"#347BD7":online?"#099974":exists?"#C57913":"#8095AD");
            UpdateCaption();
            buttonText.Text=busy?(phase!=""?phase:"请稍候"):!known?"重新检查":exists?(online?"断开连接":"取消连接"):
                net!=null && net.NeedsSetup?"自动配置并连接":"连接校园网";
            AutomationProperties.SetName(primary,buttonText.Text);
            primary.IsEnabled=!busy && !checking;
            primary.Background=Color(exists?"#1A506C":"#2161CE");
            refresh.IsEnabled=!checking && !busy;
            El<Button>("Rules").IsEnabled=!checking && !busy;
            gateway.Text=net==null?(checking?"正在检测…":"—"):net.Adapter+"   ·   "+net.Gateway;
            gateway.ToolTip=gateway.Text;
            direct.Text=net==null?"—":net.Stale>0?"网关已变更":net.NeedsRoutes?
                (net.Endpoints.Length-net.Ready)+" 个入口待直连":net.Ready+" / "+net.Endpoints.Length+" 已直连";
            El<Grid>("PathRow").ToolTip=net==null?null:String.Join("\n",net.Paths);
            El<Grid>("CampusRow").ToolTip=net==null?null:String.Join("\n",net.Desired);
            direct.Foreground=Color(net==null?"#6D8091":net.NeedsRoutes?"#A05B09":"#078163");
            campus.Text=net==null?"—":net.MissingProfile?"首次连接时自动配置":
                net.NeedsSetup?net.Desired.Length+" 个网段待应用":online?net.Active+" / "+net.Desired.Length+" 已生效":net.Configured+" 个网段已配置";
            string tip=notice;
            bool warn=warning;
            if (phase=="") {
                if (statusError!="") { tip=statusError; warn=true; }
                else if (online && !warning && networkError!="") { tip=networkError; warn=true; }
                else if (online && !warning && net!=null && net.NeedsRoutes) { tip="入口路径已变化，请保存远程工作后重新连接。"; warn=true; }
                else if (networkError!="" && notice=="") { tip=networkError; warn=true; }
                else if (tip=="") {
                    if (checking && net==null) tip="正在检查本地网关和直连路由…";
                    else if (online && net!=null && net.NeedsSetup) tip="已保存分流设置，下次连接时生效。";
                    else if (online && net!=null && net.Active<net.Desired.Length) { tip="部分校园分流路由尚未生效，请稍后刷新。"; warn=true; }
                    else if (online) tip="关闭窗口后，VPN 将保持连接。";
                    else if (exists) tip="请在 Windows 登录窗口中完成验证。";
                    else if (net!=null && net.MissingProfile) tip="首次连接将创建 Windows 学生 VPN，并配置 "+net.Desired.Length+" 个分流网段。";
                    else if (net!=null && net.NeedsSetup) tip="连接时将自动应用已保存的分流设置。";
                    else if (net!=null && net.NeedsRoutes) tip="连接时会申请管理员权限，仅为需要直连的入口设置路由。";
                    else tip="请在 Windows 登录窗口中使用 jAccount 验证。";
                }
            }
            description.Text=tip;
            description.ToolTip=String.IsNullOrEmpty(tip)?null:tip;
            description.Foreground=Color(warn?"#A64D24":"#526982");
        }
        private void Spinner(bool show) {
            spin.BeginAnimation(RotateTransform.AngleProperty, show && SystemParameters.ClientAreaAnimation?
                new DoubleAnimation(0,360,TimeSpan.FromMilliseconds(920)) { RepeatBehavior=RepeatBehavior.Forever }:null);
        }
        private async Task Tick() {
            UpdateCaption();
            if (checking || busy || polling || closed || editing) return;
            if (DateTime.UtcNow>=recheck) { await Refresh(false); return; }
            if (++ticks%3==0) {
                polling=true;
                try {
                    var next=await Task.Run(()=>service.Read());
                    if (busy || checking || closed) return;
                    bool changed=session==null || next.Handle!=session.Handle || next.Connected!=session.Connected || statusError!="";
                    SetSession(next);
                    if (changed) { net=null; Paint(); CheckLater(1); }
                } catch (Exception ex) {
                    if (!busy && !checking) { statusError=Short(ex.Message); Paint(); }
                } finally { polling=false; }
            }
        }
        internal async Task Refresh(bool explicitClick) {
            if (busy || checking || closed || editing) return;
            recheck=DateTime.MaxValue;
            checking=true;
            if (explicitClick) { warning=false; notice=""; }
            Spinner(true); Paint();
            try {
                SetSession(await Task.Run(()=>service.Read()));
                Paint();
                try { net=await Task.Run(()=>service.Inspect()); networkError=""; }
                catch (Exception ex) { net=null; networkError=Short(ex.Message); }
                var newest=await Task.Run(()=>service.Read());
                if (newest.Handle!=session.Handle) CheckLater(2);
                SetSession(newest);
            } catch (Exception ex) { statusError=Short(ex.Message); }
            finally { checking=false; Spinner(false); Paint(); }
        }
        private void Phase(string headline,string detail) { phase=headline; notice=detail; warning=false; Paint(); }
        internal async Task Act() {
            if (busy || checking || closed || editing) return;
            if (session==null || statusError!="") { await Refresh(true); return; }
            busy=true;
            Spinner(true);
            string final="";
            bool warn=false;
            try {
                var owner=new WindowInteropHelper(View).Handle;
                if (session.Exists) {
                    Phase("正在断开连接","正在断开交大 VPN，请稍候…");
                    IntPtr expected=session.Handle;
                    await Task.Run(()=>service.Disconnect(expected));
                } else {
                    Phase("正在检查网络","正在确认网关和临时直连路由…");
                    var n=await Task.Run(()=>service.Inspect());
                    if (!n.Disconnected) throw new InvalidOperationException("交大 VPN 状态已变化，请刷新。");
                    net=n;
                    if (n.NeedsSetup) {
                        Phase("正在配置校园网",n.MissingProfile?"正在创建 Windows 学生 VPN 并设置校园分流…":"正在更新校园分流网段…");
                        n=await Task.Run(()=>service.Configure());
                        if (n.NeedsSetup || !n.Disconnected) throw new InvalidOperationException("配置尚未完成，请刷新后重试。");
                        net=n;
                    }
                    if (n.NeedsRoutes) {
                        Phase("正在设置路由","请在 Windows 权限窗口中选择“是”。");
                        n=await Task.Run(()=>service.Prepare(owner));
                    }
                    if (n.NeedsRoutes || !n.Disconnected) throw new InvalidOperationException("网络状态变化，请刷新后重试。");
                    if (n.NeedsSetup) throw new InvalidOperationException("配置已变化，请重新连接。");
                    net=n;
                    Phase("正在连接校园网","请在 Windows 登录窗口中完成 jAccount 验证。");
                    await View.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Background);
                    if (!service.Dial(owner)) final="已取消登录，可随时重新连接。";
                    else {
                        var s=await Task.Run(()=>service.Read());
                        for(int i=0;!s.Connected && i<8;i++) {
                            await Task.Delay(350);
                            s=await Task.Run(()=>service.Read());
                        }
                        if (!s.Connected) throw new InvalidOperationException("Windows 尚未确认连接，请稍后刷新状态。");
                        SetSession(s);
                        Phase("已连接校园网","正在检查校园分流路由…");
                    }
                }
            } catch (OperationCanceledException ex) { final=Short(ex.Message); }
            catch (Exception ex) { final=Short(ex.Message); warn=true; }
            phase=""; notice=""; busy=false; net=null;
            await Refresh(false);
            if (final!="") { notice=final; warning=warn; Paint(); }
            if (session!=null && session.Connected && net!=null && net.Active<net.Desired.Length) CheckLater(4);
        }
    }

    internal static class Program {
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window,int how);
        [STAThread] private static int Main(string[] args) {
            try {
                if (args.Length==1 && args[0]=="--prepare-routes") return Network.Worker();
                if (args.Length!=0) return 2;
                bool first;
                using (var single=new Mutex(true,@"Local\SJTU-VPN-Campus-6243D4D8",out first)) {
                    if (!first) {
                        var self=Process.GetCurrentProcess();
                        foreach(var p in Process.GetProcessesByName(self.ProcessName)) {
                            if (p.Id==self.Id || p.SessionId!=self.SessionId || p.MainWindowTitle!="交大 VPN") continue;
                            ShowWindowAsync(p.MainWindowHandle,9);
                            SetForegroundWindow(p.MainWindowHandle);
                            break;
                        }
                        return 0;
                    }
                    var app=new Application();
                    var window=new Desktop(new Services());
                    return app.Run(window.View);
                }
            } catch (Exception ex) {
                if (args.Length==0) MessageBox.Show(ex.GetBaseException().Message,"交大 VPN",MessageBoxButton.OK,MessageBoxImage.Warning);
                return 1;
            }
        }
    }
}
