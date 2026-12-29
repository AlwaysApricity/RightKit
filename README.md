# RightKit

RightKit 是面向 Windows 11 x64 的右键菜单管理器设计。用户直接在仿真菜单上移动、分组、隐藏和编辑命令。默认保留 StartAllBack 的外观与右键弹出方式。独立菜单需用户主动启用。

**当前状态为设计评审。** 仓库包含静态设计、需求、技术方案与图标。尚未开发应用或安装扩展，也未进行实机兼容性验证。

[阅读 29 页合订版](output/pdf/RightKit-Review.pdf) · [首版需求与 14 条验收用例](docs/requirements.md) · [界面与交互](docs/interaction.md) · [技术方案](docs/architecture.md)

![直接在菜单中整理开发工具](docs/design/01-editor.png)

## 设计稿

| 位置 | 关注点 |
| --- | --- |
| [01 选中文件夹](docs/design/01-editor.png) | 分组、拖动、命令属性 |
| [02 Windows 11 首层](docs/design/02-system.png) | 多选与混选、共享扩展 |
| [03 经典菜单](docs/design/03-classic.png) | 桌面与文件夹分别隐藏 |
| [04 独立菜单](docs/design/04-appearance.png) | 显示模式、圆角、间距、配色与透明度 |
| [05 查看更改](docs/design/05-review.png) | 统一应用前检查影响范围 |
| [06 历史记录](docs/design/06-history.png) | 撤销与恢复冲突 |
| [07 设置](docs/design/07-settings.png) | StartAllBack 共存和简体中文、繁體中文、English |

## 评审材料

- [三语文案与验收](docs/localization.md)
- [五个本地参考项目与源码依据](docs/references.md)
- [黑底 R 图标及生成说明](assets/brand/README.md) · [PNG](assets/brand/RightKit.png) · [ICO](assets/brand/RightKit.ico)

开发前最需要验证的是独立模式能否直接响应右键，以及第三方命令被移入分组后能否继续处理全部选中对象。第一组共存测试以 StartAllBack 3.9.29 为基线。