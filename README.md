# 私人定制

Windows 桌面工具，集成截图标注、离线识字、中英原位翻译、定时关机、日程提醒、番茄专注和四象限备忘录。当前版本为 **1.6.0**，适用于 64 位 Windows 10（1809 及以上）与 Windows 11。

全新安装后，登录 Windows 时默认在托盘运行。可在 **软件设置** 中关闭自启动。直接升级会保留原来的开关状态。公开版本不带个人预设。

## 截图与本机翻译

进入「小工具」，点「开始截图」或使用 **Ctrl + Alt + A** 框选。工具栏第二行可以直接点 **提取文字**、**翻译文本** 和 **智能修图**。完成后按 **Ctrl + V** 粘贴截图。操作说明见 [使用说明](使用说明.md)。

- 本机识字使用 [Tesseract](https://github.com/tesseract-ocr/tesseract)。框选后直接在原图拖选，支持复制选中、复制全部和 Ctrl + C。
- [Argos Translate](https://github.com/argosopentech/argos-translate) 中英模型通过 [CTranslate2](https://github.com/OpenNMT/CTranslate2) 在本机 CPU 上运行。译文按文字原位置回填，可切换原图、复制译文或撤销。
- 本机识字与中英翻译无需密钥。只有手动点 **AI 重新识别**、**AI 精准翻译** 或确认发送修图请求才将相关内容发给 [DeepSeek](https://api-docs.deepseek.com/zh-cn/guides/vision/)，可能产生费用。软件设置里的 **测试连接** 仅[查询模型列表](https://api-docs.deepseek.com/zh-cn/api/list-models/)。

## 第一次使用

| 页面 | 可以做什么 |
| --- | --- |
| 小工具 | 计算器、Windows 11 录屏、截图与置顶、原位选字和翻译。点击截图旁的组合键可换键。 |
| 定时关机 | 关机、重启、空闲锁屏。表针显示当前时间，外圈表示剩余比例。防误关机下方可控制已验证的实体显示器。 |
| 备忘录 | 四象限和列表支持按今日、本周和本月筛选。每周重复可单选或多选星期。 |
| 日程提醒 | 查看公历和农历，添加每周、每月或每年提醒，从 QQ 邮箱选择日历或导入本地 `.ics` 文件。 |
| 番茄专注 | 分针、秒针随倒计时逆时针转动，暂停后保留剩余时间和进度。 |
| 软件设置 | 自启动、托盘、声音、运行记录、DeepSeek 和电源计划管理。 |
| 邮箱设置 | 自定义每日未关机提醒时间，测试发信，手动发送加密备份或导入数据库。 |

首次使用建议先试用**预览提醒**。新配置默认不开启电源计划。启用计划前请保存工作，检查时间、动作及防误关机设置。程序需要保持运行才能提醒或执行任务。

## 使用前请注意

- **防止数据丢失**　关机受阻时默认允许强制重试一次。先保存工作，可在 **定时关机 → 提醒设置** 中关闭此功能。程序最少等待 60 秒，只有确认 Windows 报告关机失败、存在应用阻止记录、期间没有键鼠操作且系统未在关机时才会重试。
- **远程使用**　自动锁屏会参考远程会话、活动虚拟屏和远控组件。不同软件、驱动有差异，长时间只看画面可手动暂停。熄屏需支持 DDC/CI 的独立外接屏，先在现场完成唤醒验证。
- **客户端运行**　退出程序、休眠或停电时无法执行任务或发信。新版本沿用原有数据，无需卸载旧版。

## 邮箱和日历

- 每日未关机提醒默认设为下午 11:00。设置上午或下午、小时和分钟，开启后点 **保存设置**。到点仍开机且程序运行时，每天最多尝试发送一次。
- **立即备份** 会将加密附件 `私人定制数据库.srdz` 发到填写的收件邮箱。请单独保存备份密码。**导入数据库** 可以先预览，再合并或覆盖。导入的电源计划须核对后方可运行。详见 [备份与恢复](使用说明.md#数据备份与恢复)。
- 仓库中不含个人账号、授权码或私人预设。邮箱和 QQ 日历分别使用各自服务生成的授权码，授权码由 Windows 按当前用户加密保存。
- 依次打开 **日程提醒 → 导入 QQ 日历 → 读取并预览**，选择要导入的日历，预览后再确认。默认只勾选能识别出的个人日历，无法判断时请手动选择。
- 日程、备忘录等数据存放在本机用户配置目录 `%LOCALAPPDATA%\QingTime`。请勿把该目录、个人日历文件或含邮箱预设的安装包提交到仓库。卸载前请先备份需要保留的数据。

## 在 Windows 上编译

使用 .NET 8 SDK 和 Python 3.10 以上版本。进入包含 `QingTime.csproj` 的项目文件夹，在 PowerShell 中运行以下命令。

```powershell
python .\prepare_offline.py
dotnet publish .\QingTime.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o .\publish
```

第一步下载指定版本的识别引擎、中英模型和嵌入式运行库，校验 SHA-256 后写入 offline 目录。构建时需要网络，使用本机识字和中英翻译时无需联网。大文件与下载缓存未纳入版本库。

输出程序位于 `publish\QingTime.exe`。以下命令可以在模拟模式下执行检查，不登录邮箱、不发送邮件、不调用真实电源操作。

```powershell
$p = Start-Process -FilePath .\publish\QingTime.exe -ArgumentList '--check checks' -WindowStyle Hidden -PassThru -Wait
$p.ExitCode
Get-Content .\checks\checks.txt -Tail 1
```

如需制作安装包，请确保 `publish` 目录保留本次发布生成的程序、offline 目录、offline_worker.py 和第三方声明。用 Inno Setup 6 打开 `Setup.iss` 并编译，生成的文件在 `installer` 目录。安装时默认选择 `E:\关机软件`，可自行修改路径。

## 项目结构

- `Program.cs`、`Ui.cs`、`Theme.xaml` 提供窗口与样式。
- `Schedule.cs`、`Protection.cs`、`Alerts.cs` 处理计划、防误关机和弹窗。
- `Agenda.cs`、`Luna.cs`、`QqCalendar.cs`、`ImportEvents.cs` 处理日历和导入。
- `Memo.cs`、`MemoTime.cs` 处理备忘录与重复提醒。
- `BackupData.cs`、`BackupFile.cs`、`BackupDialog.cs` 处理手动备份、导入和回退。
- `Verify.cs`、`Regression.cs`、`CalendarTests.cs` 及 V12Tests.cs 至 V16Tests.cs 提供离线检查。

截图编辑、原位选字及翻译代码见 RegionEditor.cs、ShotBar.cs、TextSelection.cs、LocalLanguage.cs 和 TranslationOverlay.cs。关机核对、空闲锁屏与外接屏控制见 ShutdownObserver.cs、IdleLock.cs、DesktopScreens.cs 和 LocalDisplay.cs。

运行库与依赖的许可声明见 [OfflineNotices.txt](OfflineNotices.txt) 和 [ThirdPartyNotices.txt](ThirdPartyNotices.txt)。
