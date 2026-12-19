using System;
using System.Collections.Generic;
using System.Linq;
namespace Campus {
    internal static class Routing {
        internal static readonly string[] Targets = { "111.186.48.0/32","111.186.54.0/32" };
        internal static readonly string[] Networks = { "202.120.0.0/18","202.121.176.0/21","111.186.0.0/19","111.186.32.0/20","111.186.56.0/21" };
        private static void Verify(IProvider db,Route uplink) {
            foreach (var prefix in Targets) {
                var best=db.Best(prefix.Split('/')[0]);
                if (best==null || best.Prefix!=prefix || !best.SamePath(uplink))
                    throw new InvalidOperationException("入口 "+prefix.Split('/')[0]+" 未走物理网卡，请检查网络。");
            }
        }
        internal static Snapshot Scan(IProvider db,bool apply) {
            var profile=db.ReadProfile();
            var cards=db.Physical();
            var rows=db.Routes(false);
            var gateway=rows.Where(r=>r.Prefix=="0.0.0.0/0" && r.Alive && r.Next!="0.0.0.0" &&
                !String.IsNullOrEmpty(r.Next) && cards.Any(c=>c.Up && c.Index==r.Index))
                .OrderBy(r=>(long)r.Metric+r.InterfaceMetric).ThenBy(r=>r.Index).ThenBy(r=>r.Next).FirstOrDefault();
            if (gateway==null) throw new InvalidOperationException("未找到可用的物理网关，请先连接 Wi-Fi 或网线。");
            var entries=rows.Where(r=>Targets.Contains(r.Prefix)).ToArray();
            var missing=Targets.Where(p=>!entries.Any(r=>r.Prefix==p && r.SamePath(gateway))).ToArray();
            var stale=entries.Where(r=>!r.SamePath(gateway)).ToArray();
            if (stale.Length>0) {
                var saved=db.Routes(true);
                foreach (var r in stale) {
                    if (r.Protocol!=3 || r.Metric!=1 || !cards.Any(c=>c.Index==r.Index) || saved.Any(x=>x.Prefix==r.Prefix))
                        throw new InvalidOperationException("检测到其他来源的入口路由 "+r.Prefix+"，已保留原设置。请先核对路由。");
                }
            }
            if (profile!=null && profile.Networks.Except(Networks).Any())
                throw new InvalidOperationException("交大 VPN 的分流范围已变化，请先核对 Windows 配置。");
            var snapshot=new Snapshot {
                Adapter=gateway.Alias, Gateway=gateway.Next, Ready=Targets.Length-missing.Length,
                Stale=stale.Length, MissingProfile=profile==null,
                Configured=profile==null?0:profile.Networks.Intersect(Networks).Count(),
                Active=rows.Where(r=>r.Alive && r.Alias==Ras.Profile).Select(r=>r.Prefix).Intersect(Networks).Count(),
                Disconnected=profile==null || profile.Disconnected
            };
            if (apply && (snapshot.NeedsSetup || !snapshot.Disconnected))
                throw new InvalidOperationException("当前用户的交大 VPN 尚未就绪，已停止更新入口路由。");
            if (!snapshot.NeedsRoutes) { Verify(db,gateway); return snapshot; }
            if (!apply) return snapshot;
            var confirm=db.ReadProfile();
            if (confirm==null || confirm.Id!=profile.Id || !confirm.Disconnected ||
                confirm.Networks.Length!=Networks.Length || confirm.Networks.Except(Networks).Any())
                throw new InvalidOperationException("VPN 状态或校园分流设置已变化，请刷新后重试。");
            var added=new List<Route>();
            var removed=new List<Route>();
            try {
                foreach (var prefix in missing) {
                    Route route=gateway.For(prefix);
                    db.Add(route);
                    added.Add(route);
                }
                foreach (var route in stale) {
                    db.Remove(route);
                    removed.Add(route);
                }
                var result=Scan(db,false);
                if (result.NeedsRoutes || result.NeedsSetup || !result.Disconnected || result.Gateway!=gateway.Next || result.Adapter!=gateway.Alias)
                    throw new InvalidOperationException("网络已改变，请重试。");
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
