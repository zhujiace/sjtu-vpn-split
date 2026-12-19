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
            internal int elevated,dials,ends,setups;
            internal Preferences selected=Preferences.Defaults();
            internal override Preferences GetRules() { return selected; }
            internal override void SaveRules(string[] values,bool reset) { selected=new Preferences(values); }
            internal bool connected,prepared,decline,cancel,fail,missing,first,setupError;
            internal override Snapshot Inspect() {
                if(fail) throw new InvalidOperationException("未找到可用的物理网关，请先连接 Wi-Fi 或网线。");
                return new Snapshot { Adapter="Wi-Fi",Gateway="192.0.2.1",Ready=prepared?2:0,
                    Endpoints=new[]{"111.186.48.0","111.186.54.0"}, Desired=selected.Selected,
                    MissingProfile=first, Configured=first?0:missing?4:selected.Selected.Length,Active=connected?selected.Selected.Length:0, Disconnected=!connected };
            }
            internal override Session Read() {
                return new Session { Connected=connected,Handle=connected?new IntPtr(42):IntPtr.Zero,Elapsed=connected?(TimeSpan?)TimeSpan.FromSeconds(3665):null };
            }
            internal override Snapshot Configure() {
                ++setups;
                if (setupError) throw new InvalidOperationException("模拟设置失败");
                first=false;
                missing=false;
                return Inspect();
            }
            internal override Snapshot Prepare(IntPtr owner) {
                if (first || missing) throw new Exception("Incomplete profile");
                ++elevated;
                if (decline) throw new OperationCanceledException("已取消管理员授权，未发起 VPN 连接。");
                prepared=true;
                return Inspect();
            }
            internal override bool Dial(IntPtr owner) {
                if (!prepared || connected || first || missing) throw new Exception("Unexpected dial");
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
            SetupTests.Run();
            var fake=new Fake { first=true };
            var d=new Desktop(fake);
            await d.Refresh(false);
            Save(d,"Offline");
            Check(fake.dials==0 && fake.elevated==0 && fake.setups==0 && Label(d,"ActionText")=="自动配置并连接","passive first startup");
            fake.setupError=true; await d.Act();
            Check(fake.setups==1 && fake.elevated==0 && fake.dials==0,"no elevation or dial on setup failure");
            fake.setupError=false;
            fake.decline=true; await d.Act();
            Check(fake.setups==2 && !fake.first && fake.elevated==1 && fake.dials==0 && !fake.connected,"configured before UAC cancellation");
            fake.decline=false; fake.cancel=true; await d.Act();
            Check(fake.elevated==2 && fake.dials==1 && !fake.connected,"system logon cancelled");
            fake.cancel=false; await d.Act();
            Check(fake.setups==2 && fake.elevated==2 && fake.dials==2 && fake.connected && Label(d,"ActionText")=="断开连接","no duplicate setup or routes");
            Save(d,"Online");
            await d.Act();
            Check(fake.ends==1 && !fake.connected && Label(d,"ActionText")=="连接校园网","disconnect and refresh");
            fake.fail=true; await d.Act();
            Check(!fake.connected && fake.dials==2 && Label(d,"Info").Contains("物理网关"),"no gateway");
            Save(d,"NoGateway");
            fake.fail=false; fake.missing=true; await d.Act();
            Check(fake.connected && fake.dials==3 && !fake.missing && fake.setups==3,"repair missing route before dialing");
            fake.missing=false; fake.connected=true; await d.Refresh(true);
            fake.fail=true; await d.Refresh(true);
            await d.Act();
            Check(!fake.connected && fake.ends==2,"can hang up even after network loss");
            var fresh=new Fake { first=true };
            var ui=new Desktop(fresh);
            await ui.Refresh(false);
            await ui.Act();
            Check(fresh.setups==1 && fresh.elevated==1 && fresh.dials==1 && fresh.connected,"one-click first connection");
            var direct=new Fake { prepared=true };
            var editor=new Desktop(direct);
            await editor.Refresh(false);
            await editor.Act();
            Check(direct.connected && direct.elevated==0 && direct.dials==1,"physically direct connection without UAC");
            editor.OpenEditor();
            var input=(TextBox)editor.View.FindName("Entries");
            var save=(Button)editor.View.FindName("SaveRules");
            input.Text="0.0.0.0/0";
            Check(!save.IsEnabled,"prevent saving default route");
            input.Text="192.0.2.8\r\n192.0.2.128/25";
            Check(save.IsEnabled,"settings editor accepts host and CIDR");
            Save(editor,"Settings");
            await editor.SaveEditor();
            Check(direct.connected && direct.ends==0 && direct.selected.Selected.Length==7,"save without disrupting connected VPN");
            editor.OpenEditor();
            Check(input.Text.Contains("192.0.2.8/32"),"re-open normalized settings");
            ((Button)editor.View.FindName("Reset")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await editor.SaveEditor();
            Check(direct.selected.Selected.Length==5 && input.Text=="","restore default button");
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
