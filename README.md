# 交大 VPN 分流工具

用 Windows 内置的 IKEv2 连接上海交通大学学生 VPN，访问校内网站和 SSH 服务器。工具让校园 VPN 入口通过物理网卡直连，减少与其他虚拟网卡的路由冲突。没有启用其他虚拟网卡时也可以单独使用。

**[下载 Windows x64 免安装版（EXE）](https://github.com/zhujiace/sjtu-vpn-split/releases/latest/download/SJTU-VPN-win-x64.exe)**　·　[版本说明](https://github.com/zhujiace/sjtu-vpn-split/releases/latest)　·　[SHA-256 校验文件](https://github.com/zhujiace/sjtu-vpn-split/releases/latest/download/SHA256SUMS.txt)

## 快速开始

**从 v1.1.0 起，首次连接会自动创建 Windows VPN 和五条分流路由。** 无需手动填写服务器地址、运行 PowerShell 或安装其他校园 VPN 客户端。

1. 连上 Wi-Fi 或网线，保持其他校园 VPN 客户端断开。下载并双击 `SJTU-VPN-win-x64.exe`。
2. 首次使用点击 **自动配置并连接**。已有兼容配置时直接点击 **连接校园网**。如果 Windows 提示需要管理员权限，请核对所运行的程序，再授权设置临时入口路由。
3. 在 **Windows 登录窗口** 输入学生 jAccount 账号和密码。首次登录或认证服务器证书更新时，系统可能提示核对指纹，请参照[交大网络信息中心的 Windows 接入说明](https://net.sjtu.edu.cn/info/1200/3286.htm)核验。无法确认时请暂停登录，联系学校网络信息中心。

看到 **已连接校园网**、**2 / 2 已就绪** 和 **5 个网段生效** 后，就可以访问有权限的校内资源了。关闭窗口会保留连接。要断开校园 VPN，重新打开程序并点击 **断开连接**。

<p align="center">
  <img src="docs/preview.png" width="336" alt="首次运行界面，点击自动配置并连接即可创建 Windows 学生 VPN 和校园分流路由">
  <br>
  <sub>首次运行示意图，网关使用模拟数据。</sub>
</p>

> 适用于 Windows 11 x64 和有校园 VPN 使用权限的交大学生。个人开发的非官方工具，当前版本未做代码签名。可以在 [Release 页面](https://github.com/zhujiace/sjtu-vpn-split/releases/latest)核对文件的 SHA-256。

## 首次连接会改变什么

打开程序和点击“刷新”只检查网络状态。点击连接按钮后，程序按以下顺序操作。

| 步骤 | 自动处理的内容 | 保留时间 |
| --- | --- | --- |
| 创建连接 | 为当前 Windows 用户创建 `SJTU 学生 VPN（分流）`，入口为 `stu.vpn.sjtu.edu.cn`，使用 IKEv2 和启用服务器验证的 PEAP | 保留在当前用户的 VPN 列表中 |
| 设置分流 | 在该连接内保存五条校园 IPv4 路由 | 配置长期保留，路由只在 VPN 连接期间生效 |
| 检查入口 | 选择物理网卡和网关，按需设置两条直连路由并检查实际路径 | 断开后保留至重启，后续连接时自动复查 |
| 系统登录 | 由 Windows 处理 jAccount 验证，程序不收集或代填密码 | 新建配置默认不记住密码 |

**从 v1.0.0 升级**　关闭旧版窗口再打开新版即可。已有兼容连接会被复用，缺失的校园网段会自动补齐。若创建过程中断，再点一次连接即可重试。程序不会删除已有连接，也不会覆盖同名但不兼容的配置。

## 分流范围

如果其他虚拟网卡接管了 VPN 入口，校园 VPN 可能连接超时。反过来，若校园 VPN 接管默认路由，其他应用的新连接也可能受到影响。本工具按目的地址选择路径。

| 目的地址 | 网络路径 |
| --- | --- |
| `111.186.48.0/32`、`111.186.54.0/32` | 当前 Wi-Fi 或有线网卡的物理网关 |
| `202.120.0.0/18`、`202.121.176.0/21`、`111.186.0.0/19`、`111.186.32.0/20`、`111.186.56.0/21` | 交大 IKEv2 隧道 |
| 其他地址 | 继续由 Windows 和现有网络规则决定 |

程序按路由跃点数和接口跃点数之和选择可用的物理网关，不修改默认路由、系统代理或 DNS 设置。以上是本项目使用的固定 IPv4 地址，无法覆盖所有校园资源。当前不处理 IPv6、`10.x` 私网及教职工入口。

## 常见问题

| 现象 | 建议检查 |
| --- | --- |
| 首次连接时取消了权限提示或登录 | 已成功创建的 Windows 配置会保留。重新点击连接，按系统提示继续即可。 |
| 提示同名连接不兼容 | 检查是否有其他同名 VPN、所有用户连接、额外路由或不同的认证设置。确认用途后可在 Windows 中将冲突的旧连接改名，再点刷新。请勿关闭证书验证。 |
| 断开或更换 Wi-Fi 后访问异常 | 保存远程工作，断开交大 VPN 后重新连接，让程序重新检查网卡和网关。 |
| 启用虚拟网卡后连接超时 | 用下方命令检查入口解析和路由。若返回虚拟地址，请检查虚拟网卡软件的 DNS 设置，确保学校入口域名能解析到真实地址。 |
| 显示其他来源的入口路由 | 先核对是否存在手动配置的永久路由或其他网络软件的规则，请勿清空路由表。 |
| 已连接但部分服务器无法访问 | 检查目标 IP 所属网段、IPv6 优先级和服务访问权限。路由生效不代表目标服务开放。 |

以下命令仅供排查问题，正常连接无需执行。如果学校入口地址变更，请核对 [Routing.cs](Routing.cs) 中的 `Targets`。

```powershell
Resolve-DnsName stu.vpn.sjtu.edu.cn -Type A
Find-NetRoute -RemoteIPAddress 111.186.48.0
Find-NetRoute -RemoteIPAddress 111.186.54.0
```

## 从源码构建（可选）

在 Windows 11 x64 上下载仓库 ZIP 并解压，或用 Git 克隆仓库。在包含 `Build.ps1` 的目录打开 PowerShell 并运行以下命令。构建使用系统的 .NET Framework 4.8、WPF、C# 编译器和 CIM 组件，无需安装第三方 NuGet 包。

```powershell
.\Build.ps1
.\Campus.exe
```

本地编译生成 `Campus.exe`，发布时重命名为 `SJTU-VPN-win-x64.exe`。自动配置逻辑见 [Setup.cs](Setup.cs)，使用 Windows 的 [PEAP 配置接口](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/vpnclientpsprov/newbypeapauth-ps-eapconfiguration)生成认证配置，不打包任何本机 VPN 电话簿或证书。

## 测试与隐私

- `.\Build.ps1 -Test` 用模拟数据检查首次配置、重复连接、失败恢复、网关选择、登录和断开流程，另检查系统接口和内存中生成的 PEAP 设置。
- `.\Build.ps1 -LiveTest` 还会只读检查本机的物理网关和 VPN 状态。两个测试命令都不会创建 VPN、拨号、断开连接或写入系统路由。
- 提交 Issue 时请提供错误码和复现步骤。请隐藏用户名、设备名、网关、服务器地址和网络截图中的个人信息，切勿上传密码、VPN 电话簿、抓包或完整路由表。

## 停用与恢复

断开校园 VPN，关闭窗口后删除 EXE 即可停用程序。重启 Windows 可清除两条临时入口路由。删除 EXE 会保留 Windows 中的 VPN 配置。如需彻底移除程序新建的连接，可在 Windows 设置 → 网络和 Internet → VPN 中删除 `SJTU 学生 VPN（分流）`，随该连接保存的分流配置也会移除。如果复用了之前的连接，请先确认该连接不再需要。
