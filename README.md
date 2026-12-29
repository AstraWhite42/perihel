<p align="center">
  <img src="docs/perihel.png" width="132" height="132" alt="近星点">
</p>

# 近星点（perihel）

近星点在 Mac 菜单栏或 Windows 托盘显示 Codex 和 Antigravity 的剩余额度。点击图标，可以查看距离下次重置还有多久，以及当前用量比匀速预算快了还是慢了。

**[下载最新版](https://github.com/AstraWhite42/perihel/releases/latest)** · [更新日志](CHANGELOG.md) · [macOS 使用说明](docs/使用说明.md) · [反馈问题](CONTRIBUTING.md#反馈问题)

## 安装与首次使用

| 系统 | 下载文件名后缀 | 支持的服务 |
| --- | --- | --- |
| macOS 13 及以上，Apple 芯片或 Intel | `macOS-Universal.zip` | Codex、Antigravity |
| Windows 10 2004 及以上，x64（预览版） | `Windows-x64.zip` | Codex、Antigravity |

从[发布页](https://github.com/AstraWhite42/perihel/releases)下载 ZIP。每个安装包都有同名的 `.sha256` 校验文件，校验方法见[安全说明](SECURITY.md#校验安装包)。

### macOS

1. 解压通用包，将「近星点.app」拖入「应用程序」，双击打开。旧版的 `AppleSilicon.zip` 仅支持搭载 Apple 芯片的 Mac。
2. 首次打开时选择 Codex 或 Antigravity，跟随引导连接账户。以后点击屏幕顶部菜单栏的近星点图标即可打开面板。

### Windows 预览版

1. 将压缩包完整解压到准备长期使用的位置。
2. 双击文件夹里的 `Perihel.exe`。请保留同目录下的文件，程序运行时会用到它们。
3. 首次打开时选择 Codex 或 Antigravity，按引导连接账户。以后点击任务栏通知区域里的百分比或能量环即可打开面板；找不到时，展开「显示隐藏的图标」。

### 连接自己的 Codex 账户

1. 近星点会检测本机的 Codex CLI。如果尚未安装，点击引导中的安装说明；如果已经安装但未被识别，点击「选择 CLI」并指定程序路径。Windows 支持 `codex.exe` 和 npm 安装的 `codex.cmd`。
2. 如果 CLI 已经登录自己的 ChatGPT 订阅账户，直接点击「重新检测」。需要登录时，点击「打开终端登录」，按提示完成授权，再返回近星点重新检测。订阅额度需要使用 ChatGPT 账户登录。
3. 检测成功后，点击「开始使用」。卡片上最大的一项数字是剩余额度，右侧是重置倒计时。

### 连接 Antigravity

1. 按[官方说明](https://antigravity.google/docs/getting-started/?tab=cli)安装 Antigravity CLI（`agy` 1.5.22 或更高版本）。Windows 可自动检测 `PATH` 和 `%LOCALAPPDATA%\agy\bin\agy.exe`，也可手动选择 `agy.exe`。请使用 Google 账户登录，Gemini API 密钥不支持此项查询。
2. 在首次连接时选择 Antigravity。已经使用 Codex 时，点击齿轮，在 Mac 上选择「启用 Antigravity」，在 Windows 上选择「启用服务 → Antigravity」。如果已有可用的本机登录，近星点会直接读取额度。需要授权时，点击「打开终端登录」，授权完成后重新检测。
3. 两项服务同时启用时，点击面板顶部的服务名称切换卡片。切换卡片不影响图钉标识的显示来源。可在齿轮菜单中更改「菜单栏来源」或「托盘来源」。停用其中一项后，图标自动显示保留的服务。

### Mac 提示无法验证应用时

当前 Mac 版使用临时签名，尚未经过 Apple 公证。确认下载来源可信后，可在「系统设置 → 隐私与安全性」中按提示允许打开。其他处理步骤和更新方法见 [macOS 使用说明](docs/使用说明.md)。

## 查看额度

- **剩余与预算**：同一额度池的各个窗口显示在一张卡片中，优先显示 7 天窗口。进度条的填充是实际已用，竖线是按时间推算的理论已用。「领先预算 3.2%」表示实际用量比匀速预算多了 3.2 个百分点。点击预算文字可展开当前和今晚 24 时的理论用量。5 小时窗口只显示预算差值。
- **Antigravity 模型组**：同组模型共享额度。多个模型组按卡片上下排列，每张卡片同时显示该组的各个窗口。点击卡片右上角的图钉可将该组固定到菜单栏或托盘，默认优先使用 Gemini。标题中可选的额度等级来自 [CLI 状态行](https://antigravity.google/docs/cli/statusline/)的 `plan_tier`，后台独立读取。窗口以 CLI 返回为准。满额且重置时间尚未确定时，暂不显示倒计时和预算。
- **Codex 周额度历史**：点击刷新旁的时钟图标，按重置时间倒序查看各期的原定起止时间、实际与理论用量、剩余及预算差值。按原定截止时间和新窗口起点中较早的时刻结算，空档不计入上一期。[查看记录规则](docs/使用说明.md#codex-周额度历史)
- **Codex 重置机会**：面板底部显示账户可用的重置次数和最近到期时间，点击可展开逐次明细。进度条上的橙色菱形表示机会到期，悬停可看具体时间。
- **公开重置预告**：Codex 周窗口会显示来自 [Codex Resets](https://codex-resets.com) 的公开消息。有效预告会在进度条上显示紫旗，并在明细中增加预告时点的理论用量。个人额度是否已经重置，以 CLI 读取的账户数据为准。
- **刷新**：打开面板或点击刷新按钮即可更新。近星点平时每两分钟查询一次，窗口到期后每 30 秒重试。各服务独立刷新，手动刷新只查询当前服务。临时故障时，额度页保留上次成功的数据和时间。登录失效时，额度页隐藏旧账户数据，提供「重新登录」和「重试」按钮。

## 调整显示

点击面板右上角的齿轮。以下设置即时生效，退出后会自动保存。

| 设置 | 用途 |
| --- | --- |
| 菜单栏显示 / 托盘显示 | 可选剩余百分比、领先／落后百分比或仅图标。Mac 可在能量环旁显示数值。Windows 始终只占一个托盘图标位，百分比模式显示数字，「仅图标」显示能量环。 |
| 能量格熄灭方向 | 能量环的七格随剩余额度减少而逐格熄灭。默认从左上角三角形开始逆时针熄灭，也可改为顺时针。 |
| 进度条分段 | 默认按本地整点或零点分段，也可从窗口起点按等长时段划分，或选择「不分段」。 |
| 主题 | Windows 可选「半透明 · 亚克力」（默认）或「不透明 · 纯色」。macOS 可选「系统原生」或「清晰底色」。均跟随系统深浅外观。 |

## 数据与隐私

近星点通过本机 Codex CLI 或 [Antigravity CLI 的 `agy usage --json`](https://antigravity.google/docs/cli/commands/usage/) 读取额度，登录凭据由 CLI 管理。应用在本机保存连接状态、CLI 路径、显示偏好和按账户区分的 Codex 周额度历史。历史包含最近的周额度采样和已归档的窗口，不保存明文邮箱或账户 ID。Windows 的设置文件位于 `%LOCALAPPDATA%\Perihel\settings.json`。

启用 Codex 时，公开重置消息每五分钟独立检查一次，请求不携带账户信息、凭据或用量。查看额度不会发起模型推理或消耗重置机会。

## 开发者：构建与打包

两个客户端分别位于 `src/macos/`（Swift、SwiftUI）和 `src/windows/`（C#、WinUI 3）。根目录的 `version.json` 提供版本信息，构建产物统一输出到 `dist/`。

### macOS

构建需要 Swift 6.0+（Xcode 或 Command Line Tools）。版本信息统一维护在 `version.json`：`version` 为显示版本，`build` 为正整数构建号，`bundleIdentifier` 为应用标识。发布新包时更新版本号，并递增构建号；同一显示版本重新发布也需递增构建号。运行时版本、CLI 客户端标识、Info.plist 和 ZIP 名称均从该文件生成。

```sh
./scripts/build-app.sh
open "dist/近星点.app"
./scripts/package.sh
```

构建脚本分别编译 `arm64` 和 `x86_64`，用 `lipo` 合并后对应用签名。打包脚本生成 `dist/perihel-版本-build构建号-macOS-Universal.zip` 和 SHA-256 校验文件。ZIP 仅包含应用和使用说明。手动更新时，先退出应用再替换旧版。

图标由 `src/macos/tools/generate-icon.swift` 绘制，构建脚本生成各尺寸 PNG 和 ICNS 并打包。开发预览支持：

```sh
"dist/近星点.app/Contents/MacOS/perihel" --render-preview /tmp/panel.png --dark --expanded
"dist/近星点.app/Contents/MacOS/perihel" --render-preview /tmp/setup.png --setup
"dist/近星点.app/Contents/MacOS/perihel" --render-info /tmp/info.png
"dist/近星点.app/Contents/MacOS/perihel" --render-icon-levels /tmp/icons.png
```

### macOS 诊断

`./scripts/test-macos.sh` 默认按当前架构离线检查额度解析、预算计算、服务切换、设置迁移和错误隔离。在安装了 Rosetta 的 Apple 芯片 Mac 上，还可以运行 `./scripts/test-macos.sh x86_64` 验证 Intel 版本。

`--probe` 读取本机账户并输出额度摘要，可用 `--cli-path /绝对路径/codex` 指定本次运行使用的 CLI。添加 `--antigravity` 可查询 Antigravity，使用 `--agy-path /绝对路径/agy` 临时指定路径。面板预览也支持 `--antigravity` 和 `--dual`（同时读取两项服务）。`--news-probe` 单独检查重置消息接口。渲染预览时可用 `--news-fixture /绝对路径/status.json` 载入本地消息样例。

### Windows

在 Windows x64 开发机上安装 .NET 10 SDK，从仓库根目录运行：

```powershell
dotnet run --project tests/windows -c Release
dotnet publish src/windows -c Release -o dist/Windows-x64
.\dist\Windows-x64\Perihel.exe
```

`dist/Windows-x64` 包含程序和运行时。分发时请打包整个目录。调试时可用 `--cli-path "完整路径"` 和 `--agy-path "完整路径"` 分别临时指定 Codex CLI 和 Antigravity CLI，或用 `--news-fixture "完整路径"` 载入公开消息样例。

在 PowerShell 中运行以下命令可单独诊断额度或公开消息。请在 Perihel.exe 所在目录执行。诊断输出使用 UTF-8，管道让 PowerShell 等待图形程序退出。诊断可与托盘实例同时运行，不写入设置或周历史。成功时输出摘要并返回 0，失败时写入标准错误并返回 1。

```powershell
$previousEncoding = [Console]::OutputEncoding
try {
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    .\Perihel.exe --probe | Out-Host
    .\Perihel.exe --probe --antigravity | Out-Host
    .\Perihel.exe --news-probe | Out-Host
} finally {
    [Console]::OutputEncoding = $previousEncoding
}
```

### 自动检查与测试包

推送到 `main`、提交 PR 或在 [CI](https://github.com/AstraWhite42/perihel/actions/workflows/ci.yml) 中手动运行工作流，都会并行构建 macOS 和 Windows。主分支推送和手动运行可在任务页的 Artifacts 下载测试包，保留 7 天。文件名使用提交哈希的前 8 位，例如 `perihel-1234abcd-macOS-Universal.zip` 和 `perihel-1234abcd-Windows-x64.zip`。包内版本取自 `version.json`。PR 只做检查。

macOS 默认使用 Intel 运行器 `macos-26-intel`。手动运行 CI 时，勾选「在 Apple Silicon 运行器上原生测试 macOS 通用包」可改用 `macos-26`。两种运行器都生成通用包，解压后检查双架构、签名、版本、应用标识、许可证和使用说明。离线测试和图标渲染使用运行器的原生架构。

Windows 先离线测试两项服务的额度解析、套餐读取和刷新状态，再检查 x64 可执行文件、运行时、应用资源、许可证和版本文件。在 Windows 上可使用 PowerShell 7.3 或更高版本运行 `./scripts/package-windows.ps1` 生成自包含 ZIP 和 SHA-256 校验文件。

### 发布两个平台的安装包

1. 更新 `version.json`。需要手写说明时，在根目录 `CHANGELOG.md` 添加以完整标签为标题的章节，例如 `## v1.5-build30`，正文可用三级标题区分平台。章节重复或为空会阻止发布。没有对应章节时，根据上一个已发布的祖先标签之后的提交自动生成中文说明，按改动路径区分平台并附完整差异链接。
2. 确认目标提交通过 CI 后，单独推送与 `version.json` 一致的 `v<version>-build<build>` 标签。只有此类标签推送会触发 [Release](.github/workflows/release.yml)。工作流校验版本，复用 CI 验收两端安装包，再将两个 ZIP 和各自的 `.sha256` 文件发布到同一个 GitHub Release。
3. 发布任务重新下载四个附件，核对文件名、校验文件和两个 ZIP 的 SHA-256。若回下载检查失败，Release 可能已经公开，请先核对线上附件。

## 反馈与贡献

遇到问题或想参与开发，请先阅读[贡献指南](CONTRIBUTING.md)。公开截图和日志前请隐藏账户信息、登录凭据和私人路径。涉及凭据泄露或安全漏洞时，请按[安全说明](SECURITY.md#报告安全问题)联系维护者。

## 作者

白星澈AstraWhite

## 许可证

近星点采用 [MIT + NO CLAUDE（MITNC-1.0）](LICENSE) 源码可用许可证。除 Anthropic 及第 2 条定义的其他排除方外，个人和组织可以使用、修改、分发和商用本项目。再分发时须保留版权和许可声明，衍生作品也须遵守第 2 条。

近星点是独立项目。外部服务和随包分发的运行时见[第三方声明](THIRD_PARTY_NOTICES.txt)。
