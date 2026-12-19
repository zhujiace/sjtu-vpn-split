using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Text;

namespace Campus {
    internal sealed class Prefix {
        internal uint First, Last;
        internal string Text;
        internal bool Contains(uint address) { return First<=address && address<=Last; }
        internal bool Overlaps(Prefix other) { return First<=other.Last && Last>=other.First; }
        internal static uint IPv4(string value) {
            var parts=value.Split('.');
            if (parts.Length!=4) throw new InvalidOperationException("请输入完整的 IPv4 地址。");
            uint number=0;
            foreach(string item in parts) {
                byte n;
                if (item.Length==0 || item.Length>3 || (item.Length>1 && item[0]=='0') ||
                    !Byte.TryParse(item,NumberStyles.None,CultureInfo.InvariantCulture,out n))
                    throw new InvalidOperationException("IPv4 地址格式不正确。");
                number=(number<<8)|n;
            }
            return number;
        }
        static string Dotted(uint raw) {
            return String.Format(CultureInfo.InvariantCulture,"{0}.{1}.{2}.{3}",raw>>24,(raw>>16)&255,(raw>>8)&255,raw&255);
        }
        internal static Prefix Parse(string value) {
            var parts=value.Trim().Split('/');
            uint ip=IPv4(parts[0]);
            int bits=32;
            if (parts.Length>2 || (parts.Length==2 && !Int32.TryParse(parts[1],NumberStyles.None,CultureInfo.InvariantCulture,out bits)) ||
                bits<8 || bits>32) throw new InvalidOperationException("前缀长度须为 /8 到 /32，不能接管默认路由。");
            uint mask=UInt32.MaxValue<<(32-bits);
            if ((ip&mask)!=ip) throw new InvalidOperationException("网段起点应为 "+Dotted(ip&mask)+"/"+bits+"。");
            var range=new Prefix { First=ip,Last=ip|~mask,Text=Dotted(ip)+"/"+bits };
            if (ip<0x01000000 || ip>=0xe0000000 || range.Contains(0x7f000000) || ip>>24==127 ||
                (ip<=0xa9feffff && range.Last>=0xa9fe0000) || (ip<=0xc613ffff && range.Last>=0xc6120000))
                throw new InvalidOperationException("请使用可路由的 IPv4 地址，避开环回、链路本地和虚拟地址。");
            return range;
        }
    }

    internal sealed class Preferences {
        internal readonly string[] Selected;
        internal readonly string[] Retired;
        internal readonly Guid Owner;
        internal static readonly string FileName=Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SJTU-VPN-Split","routes-v1.txt");

        internal Preferences(IEnumerable<string> input,Guid owner=default(Guid),IEnumerable<string> old=null) {
            var values=new List<Prefix>();
            foreach (var line in input) {
                if (String.IsNullOrWhiteSpace(line)) continue;
                Prefix range;
                try { range=Prefix.Parse(line); }
                catch(InvalidOperationException e) { throw new InvalidOperationException("第 "+(values.Count+1)+" 项 · "+e.Message); }
                var clash=values.FirstOrDefault(v=>v.Overlaps(range));
                if (clash!=null) throw new InvalidOperationException(range.Text+" 与 "+clash.Text+" 重复或重叠。");
                if (range.Overlaps(Endpoints.Pool))
                    throw new InvalidOperationException(range.Text+" 涵盖保留的 VPN 入口地址，请缩小范围。");
                values.Add(range);
                if(values.Count>64) throw new InvalidOperationException("最多可设置 64 个网段。");
            }
            if (values.Count==0) throw new InvalidOperationException("请至少保留一个分流网段或单个 IP。");
            Selected=values.Select(v=>v.Text).ToArray();
            Retired=(old??new string[0]).Select(p=>Prefix.Parse(p).Text).Except(Selected).ToArray();
            if (Retired.Length>64 || (Retired.Length>0 && owner==Guid.Empty)) throw new InvalidOperationException("请重新保存分流设置。");
            Owner=owner;
        }
        internal static Preferences Defaults() { return new Preferences(Routing.Networks); }
        internal void CheckGateway(string gateway) {
            uint local=Prefix.IPv4(gateway);
            if (Selected.Any(p=>Prefix.Parse(p).Contains(local)))
                throw new InvalidOperationException("分流网段覆盖了当前本地网关，请缩小范围或只添加目标 IP。");
        }
        internal string[] Removals(Profile p) {
            return p!=null && p.Id==Owner && Owner!=Guid.Empty ? p.Networks.Intersect(Retired).ToArray() : new string[0];
        }
        internal void CheckProfile(Profile p) {
            if (p==null) return;
            var foreign=p.Networks.Except(Selected).Except(Removals(p)).FirstOrDefault();
            if (foreign!=null) throw new InvalidOperationException("已有其他路由 "+foreign+"，已保留。请核对后在分流设置中加入该网段。");
        }
        internal Preferences Change(IEnumerable<string> selected,Profile profile) {
            var next=new Preferences(selected);
            if (profile==null) return next;
            var known=Selected.Concat(Removals(profile));
            var retire=profile.Networks.Intersect(known).Except(next.Selected).ToArray();
            return new Preferences(next.Selected,retire.Length>0?profile.Id:Guid.Empty,retire);
        }
        internal static Preferences Read(string path) {
            if (!File.Exists(path)) return Defaults();
            if (new FileInfo(path).Length>8192) throw new InvalidOperationException("本地设置过大，请重新保存分流设置。");
            var lines=File.ReadAllLines(path,Encoding.UTF8);
            Guid owner;
            if (lines.Length<2 || !Guid.TryParse(lines[0],out owner))
                throw new InvalidOperationException("本地设置损坏，请重新保存分流设置。");
            var rows=lines.Skip(1);
            return new Preferences(rows.Where(l=>!l.StartsWith("-")),owner,
                rows.Where(l=>l.StartsWith("-")).Select(l=>l.Substring(1)));
        }
        internal void Write(string path) {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                File.WriteAllLines(temp,new[]{Owner.ToString("N")}.Concat(Selected).Concat(Retired.Select(r=>"-"+r)),new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
