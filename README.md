# 私人定制

Windows 桌面工具，集成截图标注、离线识字、中英原位翻译、定时关机、日程提醒、番茄专注和四象限备忘录。当前版本为 **1.4.0**，适用于 64 位 Windows 10（1809 及以上）与 Windows 11。

## 截图与本机翻译

进入「小工具」，点「开始截图」或使用 **Ctrl + Alt + A** 框选。工具栏第二行可以直接点 **提取文字**、**翻译文本** 和 **智能修图**。完成后按 **Ctrl + V** 粘贴截图。操作说明见 [使用说明](使用说明.md)。

- 本机识字使用 Windows OCR 和 [Tesseract](https://github.com/tesseract-ocr/tesseract)。两种识别结果可以切换。
- [Argos Translate](https://github.com/argosopentech/argos-translate) 中英模型通过 [CTranslate2](https://github.com/OpenNMT/CTranslate2) 在本机 CPU 上运行。译文按文字原位置回填，可切换原图、复制译文或撤销。
- 中英离线翻译不需要 API Key。其他语言、云端识字和智能修图可选用 [DeepSeek](https://api-docs.deepseek.com/zh-cn/guides/vision/)。只有主动点发送才会联网，可能产生费用。请先核对界面列出的发送内容。

## 第一次使用

| 页面 | 可以做什么 |
| --- | --- |
| 小工具 | 计算器、截图与置顶、滚动截图、本机识字和原位翻译。 |
| 定时关机 | 选择关机、重启或锁屏，按指定日期、每天、每周或倒计时执行。可提前 3、5 或 15 分钟提醒。 |
| 日程提醒 | 查看公历和农历，添加重复提醒，从 QQ 邮箱选择日历或导入本地 `.ics` 文件。 |
| 番茄专注 | 设置专注和休息时长，暂停、继续并查看当天统计。 |
| 备忘录 | 用四象限或列表安排待办，按今日、本周、本月筛选。支持全天、时间点和每天、每周、每月重复。 |
| 邮箱设置 | 自行填写发件、收件和 SMTP 信息，可测试发信。开启通知后，晚上 9 点至午夜的关机失败每天最多通知一次。 |

首次使用建议先试用**预览提醒**。新配置默认不开启电源计划。启用计划前请保存工作，检查时间、动作及防误关机设置。程序需要保持运行才能提醒或执行任务。

## 邮箱和日历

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
- `Verify.cs`、`Regression.cs`、`CalendarTests.cs`、V12Tests.cs、V13Tests.cs 和 V14Tests.cs 提供离线检查。

截图编辑与离线翻译代码见 RegionEditor.cs、ShotBar.cs、LocalLanguage.cs 和 TranslationOverlay.cs。

运行库与依赖的许可声明见 [OfflineNotices.txt](OfflineNotices.txt) 和 [ThirdPartyNotices.txt](ThirdPartyNotices.txt)。
