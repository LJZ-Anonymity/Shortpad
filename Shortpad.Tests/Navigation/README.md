# 设置导航窗口测试

默认跳过桌面测试。需要验收时，在 Windows 桌面会话中设置环境变量并运行测试。项目使用 COM 引用，请通过 Visual Studio MSBuild 串行构建。

```powershell
MSBuild.exe Shortpad.Tests\Shortpad.Tests.csproj /restore /m:1 /p:UseSharedCompilation=false
$env:SHORTPAD_RUN_UI_TESTS = '1'
dotnet vstest Shortpad.Tests\bin\Debug\net10.0-windows10.0.17763.0\Shortpad.Tests.dll --TestCaseFilter:FullyQualifiedName~SettingsNavigationSmokeTests
Remove-Item Env:SHORTPAD_RUN_UI_TESTS
```

测试启动隔离的子进程，验证页面恢复、搜索预览、切换记录和关闭记忆后的默认页。临时数据随子进程目录清理，截图保存在测试输出目录的 `settings-preview.png`。
