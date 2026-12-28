# 更新日志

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
