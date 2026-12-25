# 设置导航窗口检查

在 Windows 桌面会话中使用支持 COM 引用的 Visual Studio MSBuild，串行构建并运行。

```powershell
MSBuild.exe Shortpad.Tests\NavigationSmoke\NavigationSmoke.csproj /restore /m:1 /p:UseSharedCompilation=false
.\Shortpad.Tests\NavigationSmoke\bin\Debug\net10.0-windows10.0.17763.0\NavigationSmoke.exe
```

检查使用真实设置窗口，验证旧页面编号恢复、搜索预览、切换记录和关闭记忆后的默认页。测试在自身输出目录写入 `settings.ini` 和 `smoke-data`，核对数据路径后才打开数据库。运行时会短暂显示窗口，并将布局图写入同目录的 `settings-preview.png`。
