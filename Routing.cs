using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace Campus {
    internal static class Endpoints {
        // Local safety boundary for elevated host-route writes, not a claim that
        // every address in this range is a VPN server.
        internal static readonly Prefix Pool=Prefix.Parse("111.186.48.0/21");
        internal static string[] Resolve() {
            try {
                var lookup=Dns.GetHostAddressesAsync(Ras.Host);
                if (Task.WhenAny(lookup,Task.Delay(6000)).GetAwaiter().GetResult()!=lookup)
                    throw new TimeoutException("学生入口解析超时，请检查 DNS 后刷新。");
                return lookup.GetAwaiter().GetResult().Where(a=>a.AddressFamily==AddressFamily.InterNetwork)
                    .Select(a=>a.ToString()).ToArray();
            } catch(SocketException) {
                throw new InvalidOperationException("无法解析学生 VPN 入口，请检查网络和 DNS 后重试。");
            }
        }
        internal static string[] Validate(string[] addresses) {
            var list=addresses.Distinct().OrderBy(ip=>ip,StringComparer.Ordinal).ToArray();
            if (list.Length==0) throw new InvalidOperationException("学生 VPN 未返回 IPv4 地址，请检查 DNS。");
            if (list.Length>16 || list.Any(ip=>!Pool.Contains(Prefix.IPv4(ip))))
                throw new InvalidOperationException("入口解析超出预期范围，已暂停连接。请检查虚拟网卡的 DNS 或学校入口变化。");
            return list;
        }
    }
    internal static class Routing {
        internal static readonly string[] Networks = { "202.120.0.0/18","202.121.176.0/21","111.186.0.0/19","111.186.32.0/20","111.186.56.0/21" };
        internal static Snapshot Scan(IProvider db,bool apply,Preferences rules=null) {
            rules=rules??Preferences.Defaults();
            var profile=db.ReadProfile();
            rules.CheckProfile(profile);
            var cards=db.Physical();
            var rows=db.Routes(false);
            var uplinks=rows.Where(r=>r.Prefix=="0.0.0.0/0" && r.Alive && r.Next!="0.0.0.0" &&
                !String.IsNullOrEmpty(r.Next) && cards.Any(c=>c.Up && c.Index==r.Index))
                .OrderBy(r=>(long)r.Metric+r.InterfaceMetric).ThenBy(r=>r.Index).ThenBy(r=>r.Next).ToArray();
            var gateway=uplinks.FirstOrDefault();
            if (gateway==null) throw new InvalidOperationException("未找到可用的物理网关，请先连接 Wi-Fi 或网线。");
            rules.CheckGateway(gateway.Next);
            var targets=Endpoints.Validate(db.Resolve());
            var todo=new List<string>();
            var stale=new List<Route>();
            var paths=new List<string>();
            foreach (var ip in targets) {
                string host=ip+"/32";
                var best=db.Best(ip);
                if (best==null || !best.Alive) throw new InvalidOperationException("无法确认学生入口实际路径，请刷新后重试。");
                bool physical=cards.Any(c=>c.Up && c.Index==best.Index);
                // A host pin from an earlier Wi-Fi gateway must not mask a gateway change.
                bool oldPin=best.Prefix==host && best.Protocol==3 && best.Metric==1 &&
                    best.Next!="0.0.0.0" && !uplinks.Any(g=>g.SamePath(best));
                if (physical && !oldPin) {
                    paths.Add(ip+"  →  "+best.Alias+"  ·  已直连");
                    continue;
                }
                var exact=rows.Where(r=>r.Prefix==host).ToArray();
                if (exact.Any(r=>r.SamePath(gateway))) throw new InvalidOperationException("已有直连路由但未被选用，请检查其他网络规则。");
                if (exact.Length>0) {
                    if (exact.Any(r=>r.Protocol!=3 || r.Metric!=1 || !cards.Any(c=>c.Index==r.Index)) ||
                        db.Routes(true).Any(r=>r.Prefix==host))
                        throw new InvalidOperationException("入口存在其他来源的主机路由，已保留原设置。请先核对路由。");
                    stale.AddRange(exact);
                }
                todo.Add(host);
                paths.Add(ip+"  →  "+best.Alias+"  ·  待直连");
            }
            var snapshot=new Snapshot {
                Adapter=gateway.Alias, Gateway=gateway.Next, Ready=targets.Length-todo.Count,
                Endpoints=targets, Paths=paths.ToArray(), Desired=rules.Selected, Retiring=rules.Removals(profile).Length,
                MissingProfile=profile==null, Stale=stale.Count,
                Configured=profile==null?0:profile.Networks.Intersect(rules.Selected).Count(),
                Active=rows.Where(r=>r.Alive && r.Alias==Ras.Profile).Select(r=>r.Prefix).Intersect(rules.Selected).Count(),
                Disconnected=profile==null || profile.Disconnected
            };
            if (apply && (snapshot.NeedsSetup || !snapshot.Disconnected))
                throw new InvalidOperationException("当前用户的交大 VPN 尚未就绪，已停止更新入口路由。");
            if (!apply || !snapshot.NeedsRoutes) return snapshot;
            var confirm=db.ReadProfile();
            if (confirm==null || confirm.Id!=profile.Id || !confirm.Disconnected ||
                confirm.Networks.Length!=rules.Selected.Length || confirm.Networks.Except(rules.Selected).Any())
                throw new InvalidOperationException("VPN 状态或校园分流设置已变化，请刷新后重试。");
            var added=new List<Route>();
            var removed=new List<Route>();
            try {
                foreach (var prefix in todo) {
                    Route route=gateway.For(prefix);
                    db.Add(route);
                    added.Add(route);
                }
                foreach (var route in stale) {
                    db.Remove(route);
                    removed.Add(route);
                }
                var result=Scan(db,false,rules);
                if (!targets.SequenceEqual(result.Endpoints) || result.NeedsRoutes || result.NeedsSetup ||
                    !result.Disconnected || result.Gateway!=gateway.Next || result.Adapter!=gateway.Alias)
                    throw new InvalidOperationException("网络或入口已改变，请重试。");
                return result;
            } catch {
                bool partial=false;
                foreach (var r in removed) try { db.Add(r); } catch { partial=true; }
                foreach (var r in added) try { db.Remove(r); } catch { partial=true; }
                if (partial) throw new RollbackException();
                throw;
            }
        }
    }
    internal sealed class RollbackException:Exception {}
}
