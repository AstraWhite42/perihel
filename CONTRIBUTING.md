# 参与近星点

## 反馈问题

先在 [Issues](https://github.com/AstraWhite42/perihel/issues) 中搜索相同现象。新建问题时，请写明下面几项，方便复现。

- 近星点版本和构建号、操作系统版本、处理器架构。
- 受影响的服务，以及 `codex --version` 或 `agy --version` 的输出。
- 从打开面板到出现问题的操作、预期结果、实际表现，以及点击「重试」后的变化。

如果是额度显示问题，请说明是哪个模型组、哪个时间窗口。例如「Gemini 的周额度正常，5 小时额度满额时没有重置时间」。如果是布局问题，请附上主题、显示缩放比例和脱敏截图。涉及登录或凭据时，先阅读[安全说明](SECURITY.md)。

## 代码与测试

| 改动范围 | 相关文件 |
| --- | --- |
| macOS 额度读取和模型组 | `src/macos/CLIReader.swift`、`AntigravityReader.swift`、`AntigravityPlan.swift`、`Quota.swift` |
| macOS 刷新、服务切换和面板 | `src/macos/Store.swift`、`PanelView.swift`、`WindowView.swift` |
| Windows 托盘、额度和界面 | `src/windows/Services/`、`Models/`、`Views/` |
| 打包与发布 | `scripts/`、`.github/workflows/`、`version.json` |

在仓库根目录运行与改动相关的检查。

```sh
# macOS 离线测试与通用包验收
./scripts/test-macos.sh
./scripts/package.sh

# 发布说明测试
python3 tests/ci/test_release_notes.py
```

Windows 构建需要 .NET 10 SDK。运行 `dotnet run --project tests/windows -c Release` 可离线检查额度模型、CLI 交互和数据刷新，无需登录真实账户。在 PowerShell 7.3 或更高版本中运行 `./scripts/package-windows.ps1`，检查自包含 ZIP 及其校验文件。构建和预览命令见 [README](README.md)。

修改额度解析时，请用合成数据覆盖边界情况，例如满额且缺少重置时间、多个额度池、服务暂时不可用。macOS 用例位于 [QuotaTests.swift](tests/macos/QuotaTests.swift)。修改界面时，请在浅色和深色外观下检查受影响的状态。

## 提交改动

在拉取请求中说明用户能看到的变化、受影响的平台和验证结果。附图前请遮盖个人信息。新增依赖或资源时，请注明来源并更新[第三方声明](THIRD_PARTY_NOTICES.txt)。提交前请确认有权按[项目许可证](LICENSE)提供相关内容。
