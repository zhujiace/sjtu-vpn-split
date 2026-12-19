using System;
using System.Linq;
using System.Xml;
using Microsoft.Management.Infrastructure;

namespace Campus {
    internal interface IProfileSetup {
        Profile ReadProfile();
        Guid CreateProfile();
        void AddNetwork(string prefix);
    }

    internal static class Setup {
        // Do not accept a profile that silently uses Windows credentials or turns
        // off PEAP server validation. Never copy a user's trusted-root list.
        internal static bool VerifiedPeap(string xml) {
            if (String.IsNullOrWhiteSpace(xml)) return false;
            try {
                var doc=new XmlDocument { XmlResolver=null };
                doc.LoadXml(xml);
                var root=doc.DocumentElement;
                if (root==null || root.LocalName!="EapHostConfig") return false;
                var ns=new XmlNamespaceManager(doc.NameTable);
                ns.AddNamespace("h","http://www.microsoft.com/provisioning/EapHostConfig");
                ns.AddNamespace("c","http://www.microsoft.com/provisioning/EapCommon");
                ns.AddNamespace("b","http://www.microsoft.com/provisioning/BaseEapConnectionPropertiesV1");
                ns.AddNamespace("p","http://www.microsoft.com/provisioning/MsPeapConnectionPropertiesV1");
                ns.AddNamespace("v","http://www.microsoft.com/provisioning/MsPeapConnectionPropertiesV2");
                ns.AddNamespace("m","http://www.microsoft.com/provisioning/MsChapV2ConnectionPropertiesV1");
                return root.SelectSingleNode("h:EapMethod/c:Type[.='25']",ns)!=null &&
                    root.SelectSingleNode("h:Config/b:Eap[b:Type='25']/p:EapType"+
                    "[p:PeapExtensions/v:PerformServerValidation='true']"+
                    "/b:Eap[b:Type='26']/m:EapType/m:UseWinLogonCredentials[.='false']",ns)!=null;
            } catch(XmlException) { return false; }
        }
        static Profile Require(IProfileSetup store,Guid id) {
            var p=store.ReadProfile();
            if (p==null || id==Guid.Empty || p.Id!=id || !p.Disconnected ||
                p.Networks.Except(Routing.Networks).Any())
                throw new InvalidOperationException("VPN 配置或连接状态已变化，已暂停设置。请刷新后重试。");
            return p;
        }
        // A stopped run may leave a valid subset of the five routes. Resume it
        // on the next click. Never remove a user profile or overwrite its settings.
        internal static void Ensure(IProfileSetup store) {
            var p=store.ReadProfile();
            Guid id=p==null?store.CreateProfile():p.Id;
            foreach (var prefix in Routing.Networks) {
                p=Require(store,id);
                if (!p.Networks.Contains(prefix)) store.AddNetwork(prefix);
            }
            p=Require(store,id);
            if (Routing.Networks.Except(p.Networks).Any())
                throw new InvalidOperationException("Windows 尚未保存全部分流网段。请再次点击连接以补全配置。");
        }
    }

    // Only the unelevated app creates the current user's phone-book entry. The
    // elevated helper is limited to the two temporary IPv4 host routes.
    internal sealed partial class Provider {
        readonly string profileName=Ras.Profile;
        internal Provider() {}
        internal string NewPeap() {
            using (var input=new CimMethodParametersCollection {
                Arg("Peap",true,CimType.Boolean), Arg("VerifyServerIdentity",true,CimType.Boolean)
            })
            using (var options=Options())
            using (var result=session.InvokeMethod(Vpn,"PS_EapConfiguration","NewByPeapAuth",input,options)) {
                Verify(result);
                var output=(CimInstance)result.OutParameters["cmdletOutput"].Value;
                string xml=Text(output,"EapConfigXmlStream");
                if (!Setup.VerifiedPeap(xml))
                    throw new InvalidOperationException("Windows 未生成启用服务器验证的 PEAP 设置，已停止创建。");
                return xml;
            }
        }
        public Guid CreateProfile() {
            string xml=NewPeap();
            if (ReadProfile()!=null) throw new InvalidOperationException("检测到同名 VPN，已停止创建，请刷新后重试。");
            using(var input=new CimMethodParametersCollection {
                Arg("Name",profileName,CimType.String), Arg("ServerAddress",Ras.Host,CimType.String),
                Arg("TunnelType","Ikev2",CimType.String), Arg("EncryptionLevel","Required",CimType.String),
                Arg("AuthenticationMethod",new string[]{"Eap"},CimType.StringArray),
                Arg("EapConfigXmlStream",xml,CimType.String),
                Arg("SplitTunneling",true,CimType.Boolean), Arg("AllUserConnection",false,CimType.Boolean),
                Arg("RememberCredential",false,CimType.Boolean), Arg("UseWinlogonCredential",false,CimType.Boolean),
                Arg("Force",false,CimType.Boolean), Arg("PassThru",true,CimType.Boolean)
            })
            using (var options=Options())
            using (var result=session.InvokeMethod(Vpn,"PS_VpnConnection","Add",input,options)) {
                Verify(result);
                var row=(CimInstance)result.OutParameters["cmdletOutput"].Value;
                Guid id;
                if (row==null || Text(row,"Name")!=profileName || !Guid.TryParse(Text(row,"Guid"),out id) || id==Guid.Empty)
                    throw new InvalidOperationException("Windows 未确认新建的 VPN 配置，请刷新后重试。");
                return id;
            }
        }
        public void AddNetwork(string prefix) {
            if (!Routing.Networks.Contains(prefix)) throw new InvalidOperationException("未知的校园网段。");
            using(var input=new CimMethodParametersCollection {
                Arg("ConnectionName",profileName,CimType.String), Arg("DestinationPrefix",prefix,CimType.String),
                Arg("RouteMetric",(uint)1,CimType.UInt32), Arg("AllUserConnection",false,CimType.Boolean),
                Arg("PassThru",true,CimType.Boolean)
            })
            using (var options=Options())
            using (var result=session.InvokeMethod(Vpn,"PS_VpnConnectionRoute","Add",input,options)) {
                Verify(result);
            }
        }
    }
}
