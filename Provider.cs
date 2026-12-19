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
        internal Guid Id;
        internal bool Disconnected;
        internal string[] Networks;
    }
    internal interface IProvider {
        Profile ReadProfile();
        Adapter[] Physical();
        Route[] Routes(bool saved);
        string[] Resolve();
        Route Best(string ip);
        void Add(Route row);
        void Remove(Route row);
    }
    // The same local CIM classes and methods used by VpnClient and NetTCPIP.
    // No command line, runtime script, credential dialog scraping or external service.
    internal sealed partial class Provider : IDisposable,IProvider,IProfileSetup {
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
            if (result==null || result.ReturnValue==null || result.ReturnValue.Value==null)
                throw new InvalidOperationException("Windows 网络服务未确认操作，请检查权限后重试。");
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
        private Profile Lookup(bool shared) {
            using (var input=new CimMethodParametersCollection {
                Arg("AllUserConnection",shared,CimType.Boolean)
            })
            using (var options=Options())
            using (var result=session.InvokeMethod(Vpn,"PS_VpnConnection","Get",input,options)) {
                // An empty phone book yields no output parameters on some Windows versions.
                if (result!=null && result.ReturnValue==null && !result.OutParameters.Any()) return null;
                var row=Rows(result).SingleOrDefault(r=>String.Equals(Text(r,"Name"),profileName,StringComparison.OrdinalIgnoreCase));
                if (row==null) return null;
                if (shared) throw new InvalidOperationException("已有同名的所有用户 VPN。已保留原配置，请先处理名称冲突。");
                Guid id;
                var auth=(string[])Get(row,"AuthenticationMethod") ?? new string[0];
                if (!Guid.TryParse(Text(row,"Guid"),out id) || id==Guid.Empty ||
                    !String.Equals(Text(row,"ServerAddress"),Ras.Host,StringComparison.OrdinalIgnoreCase) ||
                    !String.Equals(Text(row,"TunnelType"),"Ikev2",StringComparison.OrdinalIgnoreCase) ||
                    !Convert.ToBoolean(Get(row,"SplitTunneling")) || Convert.ToBoolean(Get(row,"AllUserConnection")) ||
                    auth.Length!=1 || !auth.Contains("Eap",StringComparer.OrdinalIgnoreCase) ||
                    !Setup.VerifiedPeap(Text(row,"EapConfigXmlStream")))
                    throw new InvalidOperationException("同名 VPN 的入口、认证或分流设置不兼容。已保留原配置，请先核对。");
                var rules=(CimInstance[])Get(row,"Routes") ?? new CimInstance[0];
                return new Profile { Id=id, Disconnected=Text(row,"ConnectionStatus")=="Disconnected",
                    Networks=rules.Select(r=>Text(r,"DestinationPrefix")).Distinct().ToArray() };
            }
        }
        public Profile ReadProfile() {
            Lookup(true);
            return Lookup(false);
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
        string[] approved;
        public string[] Resolve() {
            var addresses=Endpoints.Validate(Endpoints.Resolve());
            if (approved==null) approved=addresses.Select(ip=>ip+"/32").ToArray();
            return addresses;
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
            if (approved==null || !approved.Contains(row.Prefix)) throw new InvalidOperationException("入口地址未经解析验证。");
            using (var input=new CimMethodParametersCollection {
                Arg("DestinationPrefix",row.Prefix,CimType.String), Arg("InterfaceIndex",row.Index,CimType.UInt32),
                Arg("NextHop",row.Next,CimType.String), Arg("RouteMetric",(ushort)1,CimType.UInt16),
                Arg("PolicyStore","ActiveStore",CimType.String), Arg("PassThru",true,CimType.Boolean)
            })
            using (var opts=Options())
            using (var result=session.InvokeMethod(Net,Table,"Create",input,opts)) Verify(result);
        }
        public void Remove(Route row) {
            if (approved==null || !approved.Contains(row.Prefix) || Routes(true).Any(r=>r.Prefix==row.Prefix))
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
