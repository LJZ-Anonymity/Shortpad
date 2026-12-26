# Shortpad

[![Build](https://github.com/LJZ-Anonymity/Quicker/actions/workflows/CodeMerging.yml/badge.svg?branch=Quicker)](https://github.com/LJZ-Anonymity/Quicker/actions/workflows/CodeMerging.yml)
[![最后更新](https://img.shields.io/github/last-commit/LJZ-Anonymity/Quicker)](https://github.com/LJZ-Anonymity/Quicker/commits)
[![开源协议](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![代码行数](https://aschey.tech/tokei/github/LJZ-Anonymity/Quicker)](https://github.com/LJZ-Anonymity/Quicker)
[![主要语言](https://img.shields.io/github/languages/top/LJZ-Anonymity/Quicker)](https://github.com/LJZ-Anonymity/Quicker)

---

## 项目简介

Shortpad 是一个基于 WPF（.NET 10）开发的 Windows 桌面工具。通过键鼠快捷键呼出一个按钮面板，每个按钮可以绑定一个动作，例如打开程序、文件或文件夹、运行程序，或运行插件。

本项目是独立开发的学习项目，交互思路参考了 Quicker 这类快捷操作工具。

---

## 功能

- 键鼠快捷键呼出面板
- 按钮可绑定动作：打开程序、文件、文件夹、网页，运行程序，运行插件
- 窗口句柄拾取，用于加入黑名单或绑定窗口所在进程
- 全局、通用、任务栏、桌面等场景管理
- 本地插件管理、按需加载与 MCP 集成，见 [插件管理](docs/architecture/PLUGIN_MANAGEMENT.md)。

---

## 开源协议

本项目采用 [MIT](LICENSE) 协议开源。详见 [LICENSE](LICENSE) 文件。

---

## 致谢

感谢 [Quicker](https://getquicker.net/) 提供的交互思路参考。

---

## 开发

- 开发环境：.NET 10 SDK + Visual Studio（含 WPF 与 COM 引用支持）。
- 构建：`msbuild Shortpad.sln /p:Configuration=Release`。主工程含 COM 引用，`dotnet build` 会失败。
- 测试：`dotnet test Shortpad.Tests\Shortpad.Tests.csproj --configuration Release --no-build`。
- 跨进程协议与兼容承诺见 [CONTRACTS.md](docs/architecture/CONTRACTS.md)。

---

## 声明
- 本项目与 Quicker 官方及其他第三方无关，未获得其授权，也不是其官方版本或分支。
- 项目中的图标和界面素材均为自行绘制或来自开源图标库，部分图标来自 [Lucide](https://lucide.dev)（ISC 许可），其余第三方图标来源详见 [THIRD_PARTY_LICENSES.md](THIRD_PARTY_LICENSES.md)。
- 本项目为个人学习项目，按"现状"提供，不提供任何担保。使用过程中产生的任何问题，作者不承担责任。

---

<p align="center">
  ⭐️ 如果你觉得本项目有帮助，欢迎 Star 支持！也欢迎 Issue 和 PR 共同完善。
</p>