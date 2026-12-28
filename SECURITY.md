# 安全说明

## 校验安装包

从[近星点发布页](https://github.com/AstraWhite42/perihel/releases)下载对应平台的 ZIP 和同名的 `.zip.sha256` 文件，放到同一目录，保留原文件名。在该目录打开终端，按实际版本替换示例文件名。

**macOS**

```sh
shasum -a 256 -c perihel-1.5.1-build31-macOS-Universal.zip.sha256
```

**Windows PowerShell**

```powershell
$file = 'perihel-1.5.1-build31-Windows-x64.zip'
$expected = ((Get-Content -LiteralPath "$file.sha256" -Raw) -split '\s+')[0]
(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -eq $expected
```

macOS 应显示 `OK`，Windows 应显示 `True`。如果校验不一致、文件损坏或系统报告恶意软件，请停止运行。校验值只能用于比对下载内容，不能代替开发者签名或系统检查。

## 分享诊断信息

近星点通过本机 CLI 查询额度。公开反馈通常只需提供版本、受影响的窗口和简短错误提示。

- 请勿上传登录文件、授权链接、令牌、完整终端记录或原始 CLI 响应。截图时请检查账户名称、邮箱、本机用户名和路径。
- 如果需要举例说明额度问题，请用虚构数据保留必要的字段结构。说明哪些字段缺失即可，无需提供个人用量或精确时间。
- 如登录凭据已公开，请先在对应服务撤销或轮换凭据，再移除公开内容。

## 报告安全问题

如果问题涉及读取他人数据、泄露凭据或执行非预期命令，请勿公开发布复现细节。前往仓库的 [Security 页面](https://github.com/AstraWhite42/perihel/security)，如有 **Report a vulnerability** 入口，请使用该入口私下提交。若入口不可用，请在 Issue 中仅请求维护者提供私密联系方式。

请在私密报告中提供受影响的版本、操作系统、影响范围和使用模拟数据的最小复现步骤。
