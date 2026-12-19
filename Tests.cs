using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading;
namespace Campus {
    internal static class Tests {
        private class Fake : Services {
            internal int elevated,dials,ends;
            internal bool connected,prepared,decline,cancel,fail,missing;
            internal override Snapshot Inspect() {
                if(fail) throw new InvalidOperationException("未找到可用的物理网关，请先连接 Wi-Fi 或网线。");
                return new Snapshot { Adapter="Wi-Fi",Gateway="192.0.2.1",Ready=prepared?2:0,
                    Configured=missing?4:5,Active=connected?5:0, Disconnected=!connected };
            }
            internal override Session Read() {
                return new Session { Connected=connected,Handle=connected?new IntPtr(42):IntPtr.Zero,Elapsed=connected?(TimeSpan?)TimeSpan.FromSeconds(3665):null };
            }
            internal override Snapshot Prepare(IntPtr owner) {
                ++elevated;
                if (decline) throw new OperationCanceledException("已取消管理员授权，未发起 VPN 连接。");
                prepared=true;
                return Inspect();
            }
            internal override bool Dial(IntPtr owner) {
                if (!prepared || connected) throw new Exception("Unexpected dial");
                ++dials;
                connected=!cancel;
                return connected;
            }
            internal override void Disconnect(IntPtr expected) {
                if (expected!=new IntPtr(42)) throw new Exception("Wrong handle");
                ++ends;
                connected=false;
            }
        }
        private static string Label(Desktop app,string name) {
            return ((TextBlock)app.View.FindName(name)).Text;
        }
        private static void Save(Desktop app,string name) {
            var view=(FrameworkElement)app.View.Content;
            view.Measure(new Size(448,608));
            view.Arrange(new Rect(0,0,448,608)); view.UpdateLayout();
            var bmp=new RenderTargetBitmap(672,912,144,144,PixelFormats.Pbgra32);
            bmp.Render(view);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using(var w=File.Create(name+".png")) png.Save(w);
            Console.WriteLine(name+" | "+Label(app,"Headline")+" | "+Label(app,"ActionText")+" | "+Label(app,"Gateway")+" | "+Label(app,"Direct")+" | "+Label(app,"Campus")+" | "+Label(app,"Info"));
        }
        private static void Check(bool x,string step) {
            if (!x) throw new Exception("Failed: "+step);
            Console.WriteLine("PASS "+step);
        }
        private static async Task Suite(bool live) {
            RouteTests.Run();
            var fake=new Fake();
            var d=new Desktop(fake);
            await d.Refresh(false);
            Save(d,"Offline");
            Check(fake.dials==0 && fake.elevated==0,"passive startup");
            fake.decline=true; await d.Act();
            Check(fake.elevated==1 && fake.dials==0 && !fake.connected,"UAC cancelled");
            fake.decline=false; fake.cancel=true; await d.Act();
            Check(fake.elevated==2 && fake.dials==1 && !fake.connected,"system logon cancelled");
            fake.cancel=false; await d.Act();
            Check(fake.elevated==2 && fake.dials==2 && fake.connected && Label(d,"ActionText")=="断开连接","no duplicate routes");
            Save(d,"Online");
            await d.Act();
            Check(fake.ends==1 && !fake.connected && Label(d,"ActionText")=="连接校园网","disconnect and refresh");
            fake.fail=true; await d.Act();
            Check(!fake.connected && fake.dials==2 && Label(d,"Info").Contains("物理网关"),"no gateway");
            Save(d,"NoGateway");
            fake.fail=false; fake.missing=true; await d.Act();
            Check(!fake.connected && fake.dials==2,"fail closed on incomplete split routes");
            fake.missing=false; fake.connected=true; await d.Refresh(true);
            fake.fail=true; await d.Refresh(true);
            await d.Act();
            Check(!fake.connected && fake.ends==2,"can hang up even after network loss");
            if (!live) return;
            var actual=new Desktop(new Services());
            await actual.Refresh(false);
            Check(Label(actual,"Gateway").Contains("·"),"real physical gateway");
            Check(Label(actual,"Headline")== (Ras.Read().Connected?"已连接校园网":"未连接校园网"),"RAS UI state");
        }
        [STAThread] public static int Main(string[] args) {
            var dispatcher=Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            int rc=1;
            dispatcher.BeginInvoke(new Action(async delegate {
                try { await Suite(args.Length==1 && args[0]=="--live"); rc=0; }
                catch(Exception ex) { Console.WriteLine(ex); }
                finally { dispatcher.InvokeShutdown(); }
            }));
            Dispatcher.Run();
            return rc;
        }
    }
}
