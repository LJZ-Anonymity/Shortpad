# 发布流程

## 生成候选包

在 GitHub 的 Actions 中选择 **Release package**，点击 **Run workflow**。成功后从运行记录的 Artifacts 下载压缩包和 SHA-256 校验文件。手动运行不会创建 Release。

## 创建正式版本

1. 更新 `Shortpad/Shortpad.csproj` 的 `FileVersion` 和 `AssemblyVersion`，以及 `Shortpad/VersionInfo.json` 的版本、更新内容和发布日期。
2. 在本目录添加对应版本的发布说明，例如 `2.4.0.md`。确认说明中的下载文件名与版本一致。
3. 提交并推送代码。确认 Build Check 通过后，在要发布的提交上创建并推送同名标签，例如 `v2.4.0`。
4. **Release package** 会串行构建、测试、发布 Windows x64 自包含目录，检查关键文件并打包。成功后创建草稿 Release，附 ZIP 和 SHA-256 文件。
5. 检查草稿、下载并验收后，在 GitHub 手动发布。发布后检查 Shortpad 的更新提示。

标签必须与 `FileVersion` 和 `LatestVersion` 一致。工作流需要仓库允许 `GITHUB_TOKEN` 写入 Contents。已有同名 Release 时应先人工核对，工作流不会覆盖它。

## 本地发布

在支持 WPF 和 COM 引用的 Visual Studio MSBuild 中使用 `Shortpad/Properties/PublishProfiles/FolderProfile.pubxml`。保留完整发布目录，尤其是插件宿主、运行时和许可文件。不要启用单文件或裁剪发布，插件验证需要程序集路径。

具体版本的历史验收结果保存在 [verification](../verification/RELEASE_2.4.0.md)。
