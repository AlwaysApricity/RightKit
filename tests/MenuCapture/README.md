# MenuCapture

本机测试员手动调用的单次采样工具。只读取当前显示器上菜单及其边缘的合成像素，保存为 24 位 RGB 无损 PNG。它不会操作键盘或鼠标，不改变窗口焦点或系统设置。

在 Windows 上安装 .NET 10 SDK 和桌面运行时，在仓库根目录构建并运行合成自测。自测不读取屏幕。

```powershell
dotnet build tests/MenuCapture -c Release
.\tests\MenuCapture\bin\Release\net10.0-windows\MenuCapture.exe --self-test
```

1. 准备仅含测试样本的资源管理器窗口，标题以 `RightKit-QA` 开头。最大化窗口，确保客户区没有私人内容、通知或其他浮层。样本文件名、菜单项和四周可见背景都会写入图片。
2. 由测试员执行下方命令，在倒计时结束前切回该窗口，手动右键打开一个菜单。菜单及四周留白必须完全落在测试窗口客户区内，且位于同一显示器。等待动画结束，不要再移动鼠标或展开子菜单。

```powershell
.\tests\MenuCapture\bin\Release\net10.0-windows\MenuCapture.exe --delay-ms 5000 --output tmp/menu-original.png --margin 48
```

3. 退出码为 0 时，检查 JSON 中的菜单尺寸、DPI、窗口类名和采样区域。检查 PNG 是否完整保留阴影。默认四周各留 48 个物理像素，可指定 32 至 128。若阴影触边，须增加边距并重新采集两张样本。不要裁掉差异。
4. 在相同显示器、DPI、主题、背景、位置、菜单内容及悬浮状态下分别取样，每次使用不同文件名。按 [MenuPixels](../MenuPixels/README.md) 说明严格比对。

输出仅限仓库已有的 `tmp` 目录下尚不存在的 PNG，文件名用英文字母、数字、短横线、下划线或点号，以字母或数字开头。延时为 0 至 60000 毫秒。请直接运行项目生成的 EXE，确保使用逐显示器 DPI 清单。

工具在取样前后核对窗口。仅识别能确认归属的 Windows 经典菜单、Windows 11 菜单弹窗及仓库内 RightKit 的测试菜单。窗口来源不明、遮挡、越界、前台变化或写入失败时退出码为 2。桌面背景、跨屏菜单、级联子菜单均不在采样范围。采样期间请关闭可能含私人信息的提示，前后核对无法保证排除两次检查之间一闪而过的内容。
