# 交大 VPN 分流工具

在 Windows 上同时使用 **iKuuuVPN 虚拟网卡模式（TUN）** 和 **上海交通大学校园网**。适合需要访问校内网站或通过 SSH 连接校园服务器、又想保留现有代理连接的同学。

当 iKuuuVPN 和 aTrust 同时启用时，部分网络环境下会遇到校园 VPN 连不上、代理节点超时，或者已有连接可用但新连接失败。这个工具采用交大提供的另一种接入方式，**用 Windows 内置 IKEv2 连接学生 VPN，省去启动 aTrust 的步骤**。iKuuuVPN 由你手动开关，单独使用校园 VPN 也可以。

<p align="center">
  <img src="docs/preview.png" width="336" alt="交大 VPN 窗口示意，已连接校园网，两条入口路由就绪，五个校园网段生效">
  <br>
  <sub>界面由模拟数据生成，网关使用文档示例地址。</sub>
</p>

> 个人开发的非官方工具。当前适用于 Windows 11 x64、交大学生 jAccount 和下文指定的 IPv4 分流配置。需要有权使用学校 VPN。程序不修改 aTrust 或 iKuuuVPN，也不负责让两个客户端同时运行。

## 分流原理

连接校园 VPN 之前，Windows 已经需要访问学校的 VPN 入口。如果入口流量也进入代理虚拟网卡，校园 VPN 可能无法建立。连接后，校园资源和其他应用又可能争用默认路由。这里把两个阶段分开处理。

| 目的地址 | 走哪条路径 | 何时生效 |
| --- | --- | --- |
| 学生 VPN 的两个入口地址 | 当前 Wi-Fi 或有线网卡的物理网关 | 拨号前写入临时主机路由，重启后清除 |
| 下方列出的五个校园网段 | Windows 的交大 IKEv2 隧道 | 仅在该 VPN 连接期间生效 |
| 其他目的地址 | 继续由 Windows 和现有代理规则决定 | 工具不接管默认路由 |

程序会从可用物理网卡中按路由跃点数和接口跃点数之和选择网关，检查 `111.186.48.0/32` 和 `111.186.54.0/32` 的实际路径。缺少路由或网关发生变化时，才请求管理员授权。写入失败时会尝试回滚。两条临时路由在断开后保留，方便下次连接。

**适用范围**　上述两个入口和五个校园网段是本项目当前使用的固定配置，不能覆盖所有校园资源。程序不处理 IPv6、`10.x` 私网、代理的 DNS 策略或应用层代理规则。若学校调整入口地址，需要重新核对配置。

## 首次使用

### 1. 创建专用的 Windows 连接

参照[上海交通大学网络信息中心的 Windows 接入说明](https://net.sjtu.edu.cn/info/1200/3286.htm)中的“方法二”，在 Windows 设置 → 网络和 Internet → VPN 中添加一个仅当前用户使用的连接。建议新建专用连接，保留你已有的 VPN 配置。

| 配置项 | 本工具要求 |
| --- | --- |
| VPN 提供商 | Windows（内置） |
| 连接名称 | `SJTU 学生 VPN（分流）`，请保留空格和全角括号 |
| 服务器 | `stu.vpn.sjtu.edu.cn` |
| VPN 类型 | IKEv2 |
| 身份验证 | EAP，按学校说明使用 PEAP 和 jAccount |

学校提供多种接入选项，本工具只识别表中这一种。请按学校指引核验认证服务器信息，不要关闭证书验证。**创建完成后先保持断开**，继续设置分流。已经具备完全相同配置的用户可以跳到第 3 步。

### 2. 只为该连接配置校园网段

以下命令在当前用户的 Windows PowerShell 中运行一次。它们会持久修改刚创建的 VPN 配置，启用分流并补充缺少的校园网段。主程序每次连接时只维护入口的两条临时路由。不要给这个专用连接额外添加默认路由或 IPv6 全局路由。

```powershell
& {
    $ErrorActionPreference = 'Stop'
    $name = 'SJTU 学生 VPN（分流）'
    $prefixes = @(
        '202.120.0.0/18'
        '202.121.176.0/21'
        '111.186.0.0/19'
        '111.186.32.0/20'
        '111.186.56.0/21'
    )
    $vpn = Get-VpnConnection -Name $name
    if ($vpn.ConnectionStatus -ne 'Disconnected' -or
        $vpn.ServerAddress -ne 'stu.vpn.sjtu.edu.cn' -or
        $vpn.TunnelType -ne 'Ikev2' -or
        'Eap' -notin $vpn.AuthenticationMethod -or $vpn.AllUserConnection) {
        throw '请先断开该 VPN，并核对第 1 步的专用连接。'
    }
    $existing = @($vpn.Routes | ForEach-Object { $_.DestinationPrefix })
    if (@($existing | Where-Object { $_ -notin $prefixes }).Count) {
        throw '该连接已有其他路由，请先核对。未修改配置。'
    }
    if (!$vpn.SplitTunneling) {
        Set-VpnConnection -Name $name -SplitTunneling $true
    }
    foreach ($prefix in $prefixes) {
        if ($prefix -notin $existing) {
            Add-VpnConnectionRoute -ConnectionName $name -DestinationPrefix $prefix -RouteMetric 1
        }
    }
    (Get-VpnConnection -Name $name).Routes | Select-Object DestinationPrefix, RouteMetric
}
```

执行后应看到五个网段。命令参考微软的 [Set-VpnConnection](https://learn.microsoft.com/en-us/powershell/module/vpnclient/set-vpnconnection) 和 [Add-VpnConnectionRoute](https://learn.microsoft.com/en-us/powershell/module/vpnclient/add-vpnconnectionroute) 文档。

### 3. 从源码构建

下载仓库 ZIP 并解压，或用 Git 克隆仓库。在包含 `Build.ps1` 的目录打开 PowerShell，运行以下命令。构建使用 Windows 上的 .NET Framework 4.8、WPF、C# 编译器和系统 CIM 组件，无需安装第三方 NuGet 包。

```powershell
.\Build.ps1
.\Campus.exe
```

构建完成后可以单独把 `Campus.exe` 放在桌面。程序仍依赖当前用户的 Windows VPN 配置，复制到另一台电脑时需要重新完成前两步。

## 日常操作

1. 连上 Wi-Fi 或网线，保持 aTrust 断开。根据需要自行开启 iKuuuVPN。
2. 打开 `Campus.exe`，点击 **连接校园网**。如需更新入口路由，确认 Windows 管理员授权提示。
3. 在 Windows 登录窗口完成 jAccount 验证。程序不收集或代填密码。
4. 确认界面显示 **已连接校园网**、**2 / 2 已就绪** 和 **5 个网段生效**，再访问有权限的校内资源。
5. 关闭窗口会保留 VPN 和现有 SSH 会话所需的网络连接。需要退出校园 VPN 时，重新打开程序并点击 **断开连接**。

切换 Wi-Fi 或网线后，先保存远程工作，再断开交大 VPN 并重新连接。重新拨号时程序会检查新的网卡和网关。

## 常见问题

| 现象 | 建议检查 |
| --- | --- |
| 找不到 VPN 或提示分流配置变化 | 核对连接名称、当前用户、学生入口、IKEv2、EAP 和五个网段。额外路由也会触发保护。 |
| 已开 TUN，校园 VPN 一直超时 | 用下方命令核对入口实际解析结果。如果代理 DNS 返回虚拟地址，可以尝试在代理客户端使用 Redir-Host，或让学校入口域名返回真实地址。工具本身不会修改 DNS。 |
| 出现其他来源的入口路由 | 先确认是否存在手工设置的永久路由或其他网络软件的规则。不要直接清空路由表。 |
| VPN 显示已连接，仍无法访问某台服务器 | 检查目标 IP 是否属于上述五个网段、域名是否优先解析到 IPv6，以及账号是否有权限。路由生效不代表目标服务开放。 |

以下命令只读取 DNS 和路由，建议在本地查看结果。若入口的实际 IPv4 地址与当前固定地址不符，请重新核对学校入口和 [Routing.cs](Routing.cs) 中的 `Targets`。

```powershell
Resolve-DnsName stu.vpn.sjtu.edu.cn -Type A
Find-NetRoute -RemoteIPAddress 111.186.48.0
Find-NetRoute -RemoteIPAddress 111.186.54.0
```

## 测试与隐私

- `.\Build.ps1 -Test` 使用模拟数据验证网关选择、补充路由、失败回滚、取消授权、登录和断开流程，并检查本机 Windows 接口是否可用。界面预览来自模拟数据。
- `.\Build.ps1 -LiveTest` 还会只读检查本机已配置的交大 VPN 和物理网关。测试不发起真实拨号、不实际断开、不写入系统路由。
- 提交 Issue 时请提供错误码和复现步骤。请隐藏用户名、设备名、网关、服务器地址和网络截图中的个人信息，切勿上传密码、VPN 电话簿、抓包或完整路由表。

## 停用与恢复

断开校园 VPN 后删除 `Campus.exe` 即可停用程序。重启 Windows 可清除临时入口路由。若要移除第 2 步的持久分流配置，可在 Windows VPN 设置中删除专为本项目新建的连接。请保留仍在使用的其他连接。
