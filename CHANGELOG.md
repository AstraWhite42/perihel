# 更新日志

## v1.7-build35

### Windows 支持 Antigravity 和双服务切换

安装 Antigravity CLI（`agy` 1.5.22 或更高版本）并登录 Google 账户后，打开近星点，点击齿轮，选择「启用服务 → Antigravity」。首次使用也可以直接选择 Antigravity。

- **切换服务，保留托盘来源**。点击面板顶部的 Codex 或 Antigravity 查看额度。两项服务独立刷新，切换面板不会改变托盘显示的额度。
- **固定常用模型组**。每张卡片显示同一组模型共享的周额度、5 小时额度等窗口。点击图钉即可固定到托盘。模型组改名后，只要稳定标识不变，仍会显示原来的组。
- **分页比较 Codex 周用量**。点击时钟图标，每页可查看 4 期记录。选择任意一期，查看实际用量、理论预算和差值。
- **区分网络故障和登录失效**。临时故障时保留上次成功读取的额度和时间，可在原处重试。登录失效时隐藏旧账户数据，提示重新登录。

### Windows 命令行诊断

运行 `Perihel.exe --probe` 查询 Codex，添加 `--antigravity` 查询 Antigravity。运行 `Perihel.exe --news-probe` 检查公开重置消息。诊断不会写入设置或周历史。

### 下载

- Windows x64 预览版请下载 `perihel-1.7-build35-Windows-x64.zip`，完整解压后运行 `Perihel.exe`。
- macOS 通用包为 `perihel-1.7-build35-macOS-Universal.zip`。Mac 端功能与 1.6 Build 34 相同，已安装该版本的用户可以跳过此次更新。

## v1.6-build34

### 回看每一期 Codex 周额度

点击刷新旁的时钟图标，即可查看已结束的 7 天窗口。Mac 可在列表里直接比较各期用量，Windows 可从下拉列表选择窗口。

- **查看预算差值**。彩条表示实际已用，竖线表示理论已用。详情同时列出剩余额度、领先或落后的百分点和最后采样时间。
- **按重置时间结算**。自然到期后到下一次使用之间的空档不计入上一期。若窗口提前重置，按新窗口起点推算结束时间，并保留原定到期时间。
- **按账户保存在本机**。从安装后首次读到周用量开始记录。实际用量取最后一次有效采样，关机或离线期间的消耗可能未计入。5 小时额度不参与历史统计。

### 界面细节

macOS 顶栏的历史、刷新、说明和设置按钮在浅色与深色外观下使用一致的图标颜色和间距。

### 下载

- macOS 13 及以上选择 `macOS-Universal.zip`，同时支持 Apple 芯片和 Intel Mac。
- Windows x64 选择 `Windows-x64.zip`，完整解压后运行 `Perihel.exe`。Windows 版仍为预览版。

## v1.5.1-build31

### 近星点现已支持 Intel Mac

搭载 Intel 处理器或 Apple 芯片的 Mac 都可以下载同一个通用包 `perihel-1.5.1-build31-macOS-Universal.zip`。系统会自动选择对应架构，最低系统要求仍为 macOS 13。

- **Intel Mac 用户**解压后，将「近星点.app」拖入「应用程序」即可安装。
- **Apple 芯片 Mac 用户**若已安装 1.5，无需为此次兼容性更新单独升级。
- **Windows x64 预览版**功能保持不变，目前仅支持 Codex。

## v1.5-build30

### macOS 新增 Antigravity 支持

现在可以在同一个菜单栏面板里切换查看 Codex 和 Antigravity 的剩余额度。已在使用 Codex 的用户，安装并登录 Antigravity CLI（`agy` 1.5.22 或更高版本）后，点击齿轮，选择「启用 Antigravity」即可。

- 如果账户有多个额度池，面板会按 CLI 返回的分组分别显示 Gemini、Claude 等模型的额度。在同一张卡片里就能看到该组的**每周额度和 5 小时额度**，具体窗口以账户返回结果为准。
- 点击卡片右上角的图钉，即可将**常用额度池固定到菜单栏**。默认优先显示 Gemini。

### macOS 界面与稳定性

- Codex 和 Antigravity 统一采用紧凑卡片，左侧突出显示剩余百分比，进度条两端标出预计开始时间和重置时间。
- 额度刷新失败时保留当前页面，可直接点击「重试」，无需重新选择 CLI。
- 修复弹窗顶部箭头与面板底色不一致的问题。
- 用完最后一次 Codex 重置机会后，明细自动收起，面板内容宽度保持稳定。

### 下载

- **Mac** 请选择 `AppleSilicon.zip` 结尾的压缩包，适用于搭载 Apple 芯片且运行 macOS 13 或更高版本的 Mac。
- **Windows** 请选择 `Windows-x64.zip` 结尾的压缩包，完整解压后运行 `Perihel.exe`。Windows 版仍为预览版，目前仅支持 Codex。

两个平台的安装包均附带 MITNC-1.0 许可证，并提供对应的 `.sha256` 校验文件。
