using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.Management.Infrastructure;
using System.Runtime.InteropServices;
using System.IO;
namespace Campus {
    // In-memory provider. All mutation tests are run against this class only.
    internal sealed class RouteTests : IProvider {
        readonly List<Route> live=new List<Route>();
        readonly List<Route> saved=new List<Route>();
        readonly List<Adapter> cards=new List<Adapter>();
        int writes;
        bool connected,failSecond,wrongBest,unconfigured;
        readonly Route lan;
        RouteTests(bool withTunnel=true) {
            lan=new Route { Index=101,Alias="Wi-Fi",Next="192.0.2.1",Prefix="0.0.0.0/0",InterfaceMetric=40,Alive=true };
            cards.Add(new Adapter { Index=101, Up=true });
            live.Add(lan);
            if (withTunnel) live.Add(new Route { Index=102,Alias="Virtual",Next="198.51.100.1",Prefix="0.0.0.0/0",Alive=true });
        }
        public Route[] Routes(bool stored) { return (stored?saved:live).ToArray(); }
        public Adapter[] Physical() { return cards.ToArray(); }
        public Profile ReadProfile() { return unconfigured?null:new Profile { Networks=Routing.Networks,Disconnected=!connected }; }
        public Route Best(string ip) { return wrongBest?lan:live.Single(r=>r.Prefix==ip+"/32"); }
        public void Add(Route row) {
            if (failSecond && writes==1) throw new InvalidOperationException("synthetic add error");
            writes++; live.Add(row);
        }
        public void Remove(Route row) {
            writes++;
            if (!live.Remove(row)) throw new InvalidOperationException("missing old row");
        }
        void ExpectFailure() {
            try { Routing.Scan(this,true); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Expected routing to stop");
        }
        static void Check(bool condition,string explanation) {
            if (!condition) throw new Exception(explanation);
            Console.WriteLine("PASS "+explanation);
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern IntPtr LoadLibraryW(string path);
        [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)]
        static extern IntPtr GetProcAddress(IntPtr module,string name);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
        static void CheckApi(string lib,string export) {
            var handle=LoadLibraryW(Path.Combine(Environment.SystemDirectory,lib));
            try { Check(handle!=IntPtr.Zero && GetProcAddress(handle,export)!=IntPtr.Zero,export+" available"); }
            finally { if (handle!=IntPtr.Zero) FreeLibrary(handle); }
        }
        internal static void Run() {
            var a=new RouteTests(false);
            a.unconfigured=true;
            var initial=Routing.Scan(a,false);
            Check(initial.NeedsSetup && initial.MissingProfile && initial.Disconnected && initial.Configured==0 && a.writes==0,"first run without any phonebook entry");
            a.ExpectFailure();
            Check(a.writes==0,"no elevated route changes before setup");
            a.unconfigured=false;
            Check(Routing.Scan(a,false).Ready==0 && a.writes==0,"read only without tunnel");
            Check(!Routing.Scan(a,true).NeedsRoutes && a.writes==2,"Wi-Fi only");
            a=new RouteTests();
            Check(Routing.Scan(a,true).Adapter=="Wi-Fi" && a.writes==2,"ignore virtual default");
            Routing.Scan(a,true);
            Check(a.writes==2,"idempotent");
            a.lan.Next="192.0.2.2";
            Check(Routing.Scan(a,true).Gateway=="192.0.2.2" && a.writes==6,"replace gateway");
            a.cards.Add(new Adapter { Index=103,Up=true });
            a.live.Add(new Route { Index=103, Alias="LAN",Next="203.0.113.1",InterfaceMetric=10,Prefix="0.0.0.0/0",Alive=true });
            Check(Routing.Scan(a,true).Adapter=="LAN" && a.writes==10,"Ethernet switch");
            a=new RouteTests(); a.live.Add(a.lan.For(Routing.Targets[0]));
            Check(!Routing.Scan(a,true).NeedsRoutes && a.writes==1,"one route missing");
            a=new RouteTests(); a.connected=true; a.ExpectFailure();
            Check(a.writes==0,"never mutate active session");
            a=new RouteTests(); a.live.Add(a.live[1].For(Routing.Targets[0])); a.ExpectFailure();
            Check(a.writes==0,"foreign protected");
            a=new RouteTests(); var old=a.lan.For(Routing.Targets[0]); old.Next="192.0.2.3";
            a.live.Add(old); a.saved.Add(old); a.ExpectFailure();
            Check(a.writes==0,"persistent protected");
            a=new RouteTests(); a.failSecond=true; a.ExpectFailure();
            Check(a.live.Count==2,"second add rollback");
            a=new RouteTests(); a.live.Add(old); a.wrongBest=true; a.ExpectFailure();
            Check(a.live.Count==3 && a.live.Contains(old),"verification failure rollback");
            CheckApi("rasdlg.dll","RasDialDlgW");
            CheckApi("rasapi32.dll","RasHangUpW");
            using(var s=CimSession.Create(null))
            using(var cls=s.GetClass(@"root\StandardCimv2","MSFT_NetRoute")) {
                var args=cls.CimClassMethods["Create"].Parameters;
                Check(args["DestinationPrefix"].CimType==CimType.String && args["RouteMetric"].CimType==CimType.UInt16 &&
                    args["InterfaceIndex"].CimType==CimType.UInt32 && args["NextHop"].CimType==CimType.String &&
                    args["PolicyStore"].CimType==CimType.String && args["PassThru"].CimType==CimType.Boolean,"local route method signature");
            }
        }
    }
}
