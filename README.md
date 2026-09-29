# AgentQuota for Windows

<p align="center">
  <img src="Assets/AgentQuota.png" width="128" alt="AgentQuota app icon" />
</p>

<p align="center">
  <a href="https://github.com/Belinda9427/AgentQuota/releases/latest"><strong>下载最新 Windows 版本</strong></a>
</p>

AgentQuota 是一个原生 Windows AI Agent 额度看板，用来集中查看本机已登录的
Claude、Codex 和 Cursor **还剩多少使用额度**。

它提供完整看板、系统托盘和可拖动的桌面浮标。浮标使用各 Agent 的本机 App
图标，直接显示 `5H`、`7D` 等核心额度，并可一键刷新。

> AgentQuota 是受
> [robinebers/openusage](https://github.com/robinebers/openusage) 启发的独立
> Windows 实现，不是 OpenUsage、Anthropic、OpenAI 或 Cursor 的官方产品。

## 下载

打开 [Releases](https://github.com/Belinda9427/AgentQuota/releases/latest)，选择：

- `AgentQuota-vX.Y.Z-win-x64.exe`：直接下载并运行；
- `AgentQuota-vX.Y.Z-win-x64.zip`：便携压缩包；
- `SHA256SUMS.txt`：用于校验下载文件是否完整、未被替换。

校验示例：

```powershell
Get-FileHash .\AgentQuota-vX.Y.Z-win-x64.exe -Algorithm SHA256
```

当前发布文件尚未购买代码签名证书，Windows SmartScreen 可能显示“未知发布者”。
请只从本仓库 Releases 下载，并在运行前核对 `SHA256SUMS.txt`。

## 能解决什么问题

同时使用多个 AI 编程工具时，额度散落在不同 App 和设置页面中，很难判断哪个
Agent 还能继续使用。AgentQuota 将它们统一成“剩余百分比”展示：

- `100%` 表示当前额度窗口尚未消耗；
- `20%` 表示还剩 20%；
- `N/A` 表示当前无法取得真实额度；
- 不会用消费金额、Token 数或估算值冒充额度。

## 当前支持

| Agent | 看板指标 | 本地登录来源 |
| --- | --- | --- |
| Claude | 5 小时、周额度、Fable 周额度 | Claude Desktop Usage 页面、Claude 本地额度历史或 Claude Code OAuth |
| Codex | 5 小时、周额度 | `~/.codex/auth.json` |
| Cursor | 账期额度、API 额度、Auto 额度 | Cursor 本地状态数据库 |

额度请求只发送到对应厂商的第一方接口。厂商修改本地登录格式或接口后，相关指标
可能暂时显示为 `N/A`。

## 界面与操作

### 桌面浮标

- 每个 Agent 使用本机已安装 App 的真实图标；
- 两行紧凑显示最常用额度窗口；
- 拖动空白区域可移动浮标；
- 点击右侧刷新图标立即更新；
- 双击浮标打开完整看板；
- 右键可打开看板、刷新、隐藏浮标或退出。

### 完整看板

- 展示各 Agent 的全部额度窗口、剩余百分比和重置时间；
- 可切换桌面浮标；
- 可选择 1、5、10 或 15 分钟刷新；
- 可选择是否开机启动；
- 关闭看板后应用继续在系统托盘运行。

## 使用前准备

- Windows 10 19041 或更高版本，x64；
- 已安装并登录需要监控的 Claude、Codex 或 Cursor；
- 从源码构建时需要 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)。

Claude Desktop 的实时额度采用只读方式读取 Usage 页的无障碍文本。Windows 版
Claude 在窗口隐藏或最小化、Usage 页未显示时，通常只会稳定暴露当前 5 小时用量，
周额度和 Fable 周额度可能显示为 `N/A`。要读取完整额度，请打开
`Claude > Settings > Usage`，保持页面可见，再点击 AgentQuota 的刷新按钮；此过程
不需要重新登录或授权 Claude 账号。

AgentQuota 不读取 Claude Desktop 的 Cookie 或内部会话存储。读取失败时，最近一次
有效额度最多缓存 15 分钟并明确标记为缓存数据；缓存过期后显示 `N/A`，不会把旧值
伪装成实时额度。Claude Code OAuth 是独立的备用来源，仅在本机已有有效凭据时使用，
AgentQuota 不会启动 `claude auth login`。

## 构建与安装

```powershell
git clone https://github.com/Belinda9427/AgentQuota.git
cd AgentQuota
.\script\build.ps1
.\script\install.ps1 -SkipBuild
```

`build.ps1` 会优先使用仓库内的 `tools/dotnet`，不存在时自动使用系统 `dotnet`。
构建产物位于：

```text
artifacts\AgentQuota-win-x64\AgentQuota.exe
```

`install.ps1` 会将应用安装到：

```text
%LOCALAPPDATA%\AgentQuotaWindows\app\AgentQuota.exe
```

同时创建桌面快捷方式并启动应用，不需要管理员权限。更新代码后重新执行上述两条
命令即可覆盖安装。

## 卸载

1. 在看板中关闭“开机启动”；
2. 从托盘或浮标右键菜单退出 AgentQuota；
3. 删除 `%LOCALAPPDATA%\AgentQuotaWindows`；
4. 删除桌面的 `AgentQuota.lnk`。

第 3 步会同时删除 AgentQuota 自己的设置和额度缓存，不会删除任何 Agent 的文件。

## 隐私与安全

- 不读取浏览器 Cookie，不检查浏览器配置；
- 不上传或持久化 access token、refresh token、API key 或认证头；
- Token 只在调用对应厂商第一方额度接口时短暂存在于内存；
- 不启动本地 Web 服务；
- 无遥测、无分析埋点、无远程崩溃上传；
- 本地缓存只保存额度百分比、更新时间和非敏感设置；
- 应用数据位于 `%LOCALAPPDATA%\AgentQuotaWindows`。

详细约束见 [AGENTS.md](AGENTS.md)，第三方归属见
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。

## 开发

```powershell
.\script\build.ps1
```

脚本会依次执行 restore、Release build、测试和 win-x64 单文件发布。测试覆盖额度
归一化、Claude 数据映射、缓存时效和敏感值脱敏。

主要目录：

```text
src/AgentQuota.Windows/   WPF 应用与 Provider 实现
tests/AgentQuota.Tests/   轻量测试程序
script/                   构建与安装脚本
```

## 更多工具

AgentQuota 收录在 [ai-toolbox](https://github.com/Belinda9427/ai-toolbox)：Claude / AI Agent
日常用到的小工具合集，每个工具都附 agent 可直接执行的安装说明。

## License

本项目使用 [MIT License](LICENSE)。OpenUsage 的 MIT 许可与归属信息单独保留在
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
