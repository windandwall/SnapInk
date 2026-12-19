# 拾帧 · SnapInk

一款 Windows 区域截图工具。按下快捷键，框选画面，添加文字、画笔或箭头，再按 Enter 把 PNG 保存到指定文件夹。

[**下载 v1.1 · Windows x64**](https://github.com/windandwall/SnapInk/releases/download/v1.1/SnapInk-1.1-win-x64.zip)　·　[使用指南](docs/guide.md)　·　[更新记录](CHANGELOG.md)　·　[全部版本](https://github.com/windandwall/SnapInk/releases)

![拾帧设置窗口](docs/settings.png)

## 快速开始

1. 将压缩包解压到可写目录，双击 `SnapInk.exe`。适用于 Windows 11 x64，使用系统的 .NET Framework 4.8。
2. 按 **Ctrl + Alt + Shift + X** 拖动框选。快捷键和保存目录都可以在设置里更改。
3. 按 **P** 画笔涂鸦、**A** 画箭头、**R** 画矩形或 **T** 输入文字。
4. 按 **Enter**、双击选区或点击 **✓** 保存。想跳过标注，可开启「框选后立即保存」。

截图按文件夹独立编号。例如，选择「课堂笔记」目录后，文件会依次保存为 `课堂笔记_001.png`、`课堂笔记_002.png`。切换目录再回来，程序会接着现有最大编号保存。

![拾帧标注工具栏与图表示例](docs/annotation.png)

## 本地运行

截图保存在本机，设置写入程序旁的 `settings.ini`。关闭窗口后可在系统托盘找到拾帧。开启自启后，Windows 会在当前用户登录时通过任务计划程序启动拾帧。

## 从源码构建

源码使用 C# 和 WPF。在 Windows PowerShell 中进入仓库根目录，执行以下命令。构建脚本使用系统自带的 .NET Framework 64 位编译器。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\source\build.ps1
```

生成文件位于 `source\SnapInk.exe`。构建完成后可运行命名测试，测试会在 `source` 下创建独立样例目录。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\source\NamingTest.ps1
```
