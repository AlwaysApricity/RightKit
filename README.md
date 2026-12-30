# RightKit · Windows 11 右键菜单管理器

[English](README.en.md) · **简体中文** · [繁體中文](README.zh-Hant.md) · [日本語](README.ja.md) · **[下载 x64 预览版](https://github.com/AlwaysApricity/RightKit/releases)** · [使用指南](docs/guide.md)

<p align="center">
  <img src="docs/images/menu-comparison.png" width="560" alt="Windows 11 经典右键菜单实机对比。左侧为整理前的 24 项，右侧为整理后的 20 项，TRAE 已移到 Code 上方。">
</p>

**24 项 → 20 项**。同一份 `.md` 文件，TRAE 排到了 Code 前面，4 个不常用的入口已隐藏。[实机示例](docs/guide.md#classic-example) 使用 `main` 分支，Preview 3 尚不支持这组操作。

RightKit 默认沿用 Windows 原生菜单。按软件名查找桌面、文件和文件夹里的右键入口，给支持的命令改名、拖拽排序或分组。改动可先预览，应用后可从「历史记录」撤销。

## 三步隐藏一个右键菜单项

1. 从 [Releases](https://github.com/AlwaysApricity/RightKit/releases) 下载安装包并运行，或解压便携版后打开 `RightKit.exe`。
2. 按 **Ctrl+F** 搜索软件名，选择要整理的位置，再选中支持「隐藏」的菜单项。
3. 点「隐藏」，核对影响范围后点「确认应用」。在相同位置重新右键检查。

WinUI 3 · C# · [AGPL-3.0-only](LICENSE)
