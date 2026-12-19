using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Management.Infrastructure;
using Microsoft.Management.Infrastructure.Options;

namespace Campus {
    internal sealed class Route {
        internal string Prefix, Next, Alias;
        internal uint Index;
        internal int Metric, InterfaceMetric, Protocol;
        internal bool Alive;
        internal bool SamePath(Route other) { return Index==other.Index && Next==other.Next; }
        internal Route For(string prefix) {
            return new Route { Prefix=prefix, Next=Next, Alias=Alias, Index=Index, Metric=1, Protocol=3, Alive=true };
        }
    }
    internal sealed class Adapter {
        internal uint Index;
        internal bool Up;
    }
    internal sealed class Profile {
        internal bool Disconnected;
        internal string[] Networks;
    }
    internal interface IProvider {
        Profile ReadProfile();
        Adapter[] Physical();
        Route[] Routes(bool saved);
        Route Best(string ip);
        void Add(Route row);
        void Remove(Route row);
    }
    // The same local CIM classes and methods used by VpnClient and NetTCPIP.
    // No command line, runtime script, credential dialog scraping or external service.
    internal sealed class Provider : IDisposable,IProvider {
        const string Net=@"root\StandardCimv2";
        const string Vpn=@"root\Microsoft\Windows\RemoteAccess\Client";
        const string Table="MSFT_NetRoute";
        readonly CimSession session=CimSession.Create(null);
        public void Dispose() { session.Dispose(); }
        static CimOperationOptions Options(string policy=null) {
            var o=new CimOperationOptions { Timeout=TimeSpan.FromSeconds(15) };
            if (policy!=null) o.SetCustomOption("PolicyStore",policy,false);
            return o;
        }
        static object Get(CimInstance i,string key) {
            var prop=i.CimInstanceProperties[key]; return prop==null?null:prop.Value;
        }
        static string Text(CimInstance i,string key) { return Convert.ToString(Get(i,key)); }
        static int Num(CimInstance i,string key) { return Convert.ToInt32(Get(i,key)); }
        static CimMethodParameter Arg(string key,object value,CimType type) {
            return CimMethodParameter.Create(key,value,type,CimFlags.In);
        }
        static void Verify(CimMethodResult result) {
            uint code=Convert.ToUInt32(result.ReturnValue.Value);
            if (code!=0) throw new InvalidOperationException("Windows 网络服务返回错误 "+code+"，请刷新后重试。");
        }
        static CimInstance[] Rows(CimMethodResult result) {
            Verify(result);
            return (CimInstance[])result.OutParameters["CmdletOutput"].Value ?? new CimInstance[0];
        }
        static Route Row(CimInstance i) {
            return new Route { Prefix=Text(i,"DestinationPrefix"), Next=Text(i,"NextHop"),
                Index=Convert.ToUInt32(Get(i,"InterfaceIndex")),Alias=Text(i,"InterfaceAlias"),
                Metric=Num(i,"RouteMetric"), InterfaceMetric=Num(i,"InterfaceMetric"),Protocol=Num(i,"Protocol"),
                Alive=Num(i,"State")==0 };
        }
        public Profile ReadProfile() {
            using (var input=new CimMethodParametersCollection {
                Arg("Name",new string[]{Ras.Profile},CimType.StringArray), Arg("AllUserConnection",false,CimType.Boolean)
            })
            using (var options=Options())
            using (var result=session.InvokeMethod(Vpn,"PS_VpnConnection","Get",input,options)) {
                var row=Rows(result).SingleOrDefault();
                if (row==null || Text(row,"Name")!=Ras.Profile) throw new InvalidOperationException("找不到「"+Ras.Profile+"」，请恢复 Windows VPN 配置。");
                var auth=(string[])Get(row,"AuthenticationMethod") ?? new string[0];
                if (!String.Equals(Text(row,"ServerAddress"),Ras.Host,StringComparison.OrdinalIgnoreCase) ||
                    !String.Equals(Text(row,"TunnelType"),"Ikev2",StringComparison.OrdinalIgnoreCase) ||
                    !Convert.ToBoolean(Get(row,"SplitTunneling")) || Convert.ToBoolean(Get(row,"AllUserConnection")) ||
                    !auth.Contains("Eap",StringComparer.OrdinalIgnoreCase))
                    throw new InvalidOperationException("交大 VPN 入口、协议或分流设置已改变，请先核对配置。");
                var rules=(CimInstance[])Get(row,"Routes") ?? new CimInstance[0];
                return new Profile { Disconnected=Text(row,"ConnectionStatus")=="Disconnected",
                    Networks=rules.Select(r=>Text(r,"DestinationPrefix")).Distinct().ToArray() };
            }
        }
        public Adapter[] Physical() {
            var rows=new List<Adapter>();
            using (var options=Options())
            foreach (var item in session.QueryInstances(Net,"WQL","SELECT * FROM MSFT_NetAdapter WHERE HardwareInterface=True AND Virtual=False",options))
            using(item) {
                if (Convert.ToBoolean(Get(item,"HardwareInterface")) && !Convert.ToBoolean(Get(item,"Virtual")))
                    rows.Add(new Adapter { Index=Convert.ToUInt32(Get(item,"InterfaceIndex")),Up=Num(item,"InterfaceOperationalStatus")==1 });
            }
            return rows.ToArray();
        }
        public Route[] Routes(bool saved) {
            var rows=new List<Route>();
            using (var options=Options(saved?"PersistentStore":"ActiveStore"))
            foreach (var item in session.EnumerateInstances(Net,Table,options))
            using(item) {
                if (Num(item,"AddressFamily")!=2) continue;
                if (!saved && Num(item,"Store")!=1) continue;
                rows.Add(Row(item));
            }
            return rows.ToArray();
        }
        public Route Best(string ip) {
            using (var input=new CimMethodParametersCollection {Arg("RemoteIPAddress",ip,CimType.String)})
            using (var opts=Options())
            using (var result=session.InvokeMethod(Net,Table,"Find",input,opts)) {
                var best=Rows(result).SingleOrDefault(r=>!String.IsNullOrEmpty(Text(r,"DestinationPrefix")));
                return best==null?null:Row(best);
            }
        }
        public void Add(Route row) {
            if (!Routing.Targets.Contains(row.Prefix)) throw new InvalidOperationException("不是交大入口地址。");
            using (var input=new CimMethodParametersCollection {
                Arg("DestinationPrefix",row.Prefix,CimType.String), Arg("InterfaceIndex",row.Index,CimType.UInt32),
                Arg("NextHop",row.Next,CimType.String), Arg("RouteMetric",(ushort)1,CimType.UInt16),
                Arg("PolicyStore","ActiveStore",CimType.String)
            })
            using (var opts=Options())
            using (var result=session.InvokeMethod(Net,Table,"Create",input,opts)) Verify(result);
        }
        public void Remove(Route row) {
            if (!Routing.Targets.Contains(row.Prefix) || Routes(true).Any(r=>r.Prefix==row.Prefix))
                throw new InvalidOperationException("已保护其他路由，不进行替换。");
            using (var options=Options("ActiveStore"))
            foreach (var item in session.EnumerateInstances(Net,Table,options))
            using (item) {
                if (Num(item,"Store")!=1 || Text(item,"DestinationPrefix")!=row.Prefix) continue;
                var current=Row(item);
                if (!current.SamePath(row) || current.Protocol!=3 || current.Metric!=1) continue;
                using (var del=Options("ActiveStore")) session.DeleteInstance(Net,item,del);
                return;
            }
            throw new InvalidOperationException("路由表已变化，请重试。");
        }
    }
}
