using Shortpad.Contracts.Models;
using Shortpad.Contracts.Mcp;
using Shortpad.Database.Core;
using Shortpad.Services.Mcp;
using Shortpad.Services.Actions;
using Shortpad.Actions;
using Shortpad.Search;
using Shortpad.Mcp;
using Shortpad.Plugins;
using System.Security.Cryptography;
using System.Text.Json;

namespace Shortpad.Managers
{
    internal sealed class McpActionService : IMcpActionService, IMcpSearchSession, IMcpCancellableSearchSession
    {
        private readonly ButtonDatabase _db = new();
        private readonly Func<ActionType, bool>? _isActionAllowed;
        private readonly Action<string, string, string>? _onCallLogged;
        private readonly Func<ButtonData, bool> _isActionGranted;
        private readonly Func<ButtonData, string, CancellationToken, Task>? _dispatch;
        private readonly McpSearchSession _session;
        private static readonly SemaphoreSlim SequenceSlots = new(32, 32);
        private readonly McpExternalSearchSession? _external;
        private readonly Func<ButtonData, McpVerifiedPlugin?> _describePlugin;
        private readonly McpPluginSearchCache? _pluginSearchCache;
        private readonly Func<ButtonData, McpVerifiedPlugin?, bool>? _verifiedGrant;
        private readonly Func<McpVerifiedPlugin, Func<bool>, Task<bool>>? _verifiedDispatch;

        private static readonly char[] WordSeparators = { ' ', '\t', '-', '_', '.', '(', ')', '[', ']', '+', '/', '\\' };

        public McpActionService(
            Func<ActionType, bool>? isActionAllowed = null,
            Action<string, string, string>? onCallLogged = null,
            Func<ButtonData, bool>? isActionGranted = null,
            Func<ButtonData, string, CancellationToken, Task>? dispatch = null,
            McpExternalSearchSession? external = null,
            Func<ButtonData, McpVerifiedPlugin?>? describePlugin = null,
            Func<McpVerifiedPlugin, Func<bool>, Task<bool>>? verifiedDispatch = null,
            Func<ButtonData, McpVerifiedPlugin?, bool>? verifiedGrant = null)
        {
            _isActionAllowed = isActionAllowed;
            _isActionGranted = isActionGranted ?? (_ => false);
            _dispatch = dispatch;
            _external = external;
            _describePlugin = describePlugin ?? McpPluginVerification.Describe;
            _pluginSearchCache = describePlugin is null ? new(_describePlugin) : null;
            _verifiedDispatch = verifiedDispatch;
            _verifiedGrant = verifiedGrant;
            _onCallLogged = onCallLogged;
            _session = new McpSearchSession(
                () => _db.GetAllButtons().Where(x => x.Data.ActionType.HasValue)
                    .Select(x => Snapshot(x.Data, x.TableName)).ToArray(),
                (id, table) => ReadSnapshot(id, table),
                ExecuteSnapshot, orderedCandidates: SearchSnapshots,
                score: (title, query) => SearchMatcher.Score(title, query));
        }

        private IEnumerable<McpActionSnapshot> SearchSnapshots(string query, CancellationToken token)
        {
            var candidates = Shortpad.Services.Search.WindowsSearchService.GetActionSnapshot(token)
                .Where(x => { token.ThrowIfCancellationRequested(); return x.Data.ActionType is { } type && Allowed(type); })
                .Select(x => { token.ThrowIfCancellationRequested(); return (Action: x, Score: SearchMatcher.Score(x.Data.Title ?? "", query)); })
                .Where(x => x.Score.HasValue).OrderBy(x => x.Score)
                .ThenBy(x => x.Action.Data.Title, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Action.TableName, StringComparer.Ordinal).ThenBy(x => x.Action.Data.ButtonID);
            foreach (var candidate in candidates)
            {
                token.ThrowIfCancellationRequested();
                yield return Snapshot(candidate.Action.Data, candidate.Action.TableName, forSearch: true);
            }
        }

        private bool Allowed(ActionType type) => (type is ActionType.LoadPlugin or ActionType.ActionSequence
            ? McpRequestOrigin.IsLoopback : !IsBlockedActionType(type)) &&
            (_isActionAllowed?.Invoke(type) ?? false);

        private McpActionSnapshot Snapshot(ButtonData data, string table, bool forSearch = false)
        {
            var type = data.ActionType!.Value;
            var plugin = type == ActionType.LoadPlugin && Allowed(type)
                ? forSearch && _pluginSearchCache is not null ? _pluginSearchCache.Get(data) : _describePlugin(data) : null;
            string? pluginGrant = type == ActionType.LoadPlugin ? McpActionConsent.Fingerprint(data, plugin) : null;
            // 使用次数在执行时改变，不属于动作身份的一部分。
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                data.ActionUid, data.ButtonID, data.Title, data.Location, data.ImagePath, data.Data1,
                data.Data2, data.Data3, data.Description, data.CreateTime, data.LatestEditTime, type, table, pluginGrant
            });
            return new(new ActionInfo(data.ButtonID, data.Title, table, type),
                Convert.ToHexString(SHA256.HashData(bytes)), Allowed(type) && IsFileTargetAllowed(data) &&
                (type != ActionType.LoadPlugin || !string.IsNullOrEmpty(pluginGrant)) &&
                (type == ActionType.LoadPlugin && _verifiedGrant != null ? _verifiedGrant(data, plugin) : _isActionGranted(data)), data.Description);
        }

        private McpActionSnapshot? ReadSnapshot(int id, string table)
        {
            if (!_db.GetAllTableNames().Contains(table, StringComparer.Ordinal)) return null;
            var data = _db.GetButtonDataByID(id, table);
            return data?.ActionType is null ? null : Snapshot(data, table);
        }

        private async Task<McpCommandResult> ExecuteSnapshot(McpActionSnapshot expected, CancellationToken ct)
        {
            var info = expected.Info;
            if (!_db.GetAllTableNames().Contains(info.TableName, StringComparer.Ordinal))
                return new("failed", "stale", "动作已删除。");
            var data = _db.GetButtonDataByID(info.ButtonId, info.TableName);
            if (data?.ActionType is null) return new("failed", "stale", "动作已删除。");
            var current = Snapshot(data, info.TableName);
            if (current.Fingerprint != expected.Fingerprint) return new("failed", "stale", "动作已更改。");
            if (!current.Allowed) return new("failed", "forbidden", "动作未获准执行。");
            ct.ThrowIfCancellationRequested();
            if (data.ActionType == ActionType.ActionSequence)
            {
                bool Authorized()
                {
                    var latest = ReadSnapshot(info.ButtonId, info.TableName);
                    return latest is not null && latest.Allowed && latest.Fingerprint == expected.Fingerprint;
                }
                if (!SequenceSlots.Wait(0)) return new("failed", "busy", "组合动作正在繁忙，请稍后重试。");
                int dispatched = 0;
                int? failedStep = null;
                void Report(SequenceStepUpdate update)
                {
                    if (update.State == SequenceStepState.Dispatched) dispatched++;
                    if (update.State == SequenceStepState.Failed) failedStep = update.Number;
                }
                try
                {
                    bool ok = await Task.Run(() => new ActionManager().RunAuthorizedSequenceAsync(
                        data, Authorized, CanRunSequenceChild, Report, ct), ct);
                    _onCallLogged?.Invoke(data.Title, ok ? "完成" : "失败", info.TableName);
                    return ok ? new("completed", "ok", "各步骤请求已完成。", dispatched)
                        : new("failed", failedStep.HasValue ? "step_failed" : "execution_failed",
                            "组合动作已停止，请检查步骤和权限。", dispatched, failedStep);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                { return new("cancelled", "cancelled", "请求已取消，已触发的步骤不会撤销。", dispatched); }
                catch (Exception)
                { return new("failed", "execution_failed", "组合动作执行请求失败。", dispatched, failedStep); }
                finally { SequenceSlots.Release(); }
            }
            if (data.ActionType == ActionType.LoadPlugin)
            {
                var plugin = _describePlugin(data);
                if (plugin is null) return new("failed", "forbidden", "插件无法验证。");
                bool Authorized()
                {
                    var latest = ReadSnapshot(info.ButtonId, info.TableName);
                    return latest is not null && latest.Allowed && latest.Fingerprint == expected.Fingerprint;
                }
                Shortpad.Helpers.Common.ActivityLog.ActionTriggered(data);
                bool ok = _verifiedDispatch is not null
                    ? await _verifiedDispatch(plugin, Authorized)
                    : await Task.Run(() => ActionManager.SharedModuleLoader.LoadVerifiedModule(plugin.Path, plugin.Hash, plugin.Id, Authorized), ct);
                if (!ok) return new("failed", "forbidden", "插件未触发或授权已变化。");
            }
            else if (_dispatch != null) await _dispatch(data, info.TableName, ct);
            else await new ActionManager().DoActionAsync(data, info.TableName, literalFileTargets: true);
            _onCallLogged?.Invoke(data.Title, "触发", info.TableName);
            return new("triggered", "ok", "已触发动作。");
        }

        private bool CanRunSequenceChild(SequenceAction child)
        {
            // 内嵌步骤没有独立授权；插件和嵌套组合暂不通过此入口执行。
            if (child.Data.ActionType is not (ActionType.OpenFile or ActionType.OpenWebsite or
                ActionType.OpenUwpApp or ActionType.OpenUri) || string.IsNullOrEmpty(child.Table)) return false;
            var current = ReadSnapshot(child.Data.ButtonID, child.Table);
            if (current is null || !current.Allowed || current.Fingerprint != Snapshot(child.Data, child.Table).Fingerprint)
                return false;
            return true;
        }

        internal static IReadOnlyList<McpConsentItem> ListConsentItems()
        {
            var db = new ButtonDatabase();
            var rows = db.GetAllButtons().Where(x => x.Data.ActionType is { } type &&
                McpActionConsent.IsSupported(type) && Guid.TryParseExact(x.Data.ActionUid, "N", out _)).ToArray();
            var unique = rows.GroupBy(x => x.Data.ActionUid, StringComparer.Ordinal)
                .Where(g => g.Count() == 1).Select(g => g.Single().Data);
            return unique.Select(data =>
            {
                string fingerprint = McpActionConsent.Fingerprint(data);
                bool excluded = McpRuntimeState.IsExcluded(data.ActionUid);
                bool plugin = data.ActionType == ActionType.LoadPlugin;
                bool verified = !string.IsNullOrEmpty(fingerprint);
                bool granted = !excluded && (!plugin || verified && McpRuntimeState.HasGrant(data.ActionUid, fingerprint));
                string status = excluded ? "已禁用" : plugin && !verified ? "插件无法验证" :
                    plugin && !granted ? "需确认插件指纹" : "默认允许";
                if (!McpRuntimeState.IsAllowed(data.ActionType!.Value)) status = "类型已关闭 · " + status;
                return new McpConsentItem(data.ActionUid, fingerprint, data.Title, data.ActionType!.Value,
                    granted, status);
            }).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }

        public IReadOnlyList<McpSearchItem> Search(string query, int limit = 8)
            => SearchCore(query, limit, default);

        public Task<IReadOnlyList<McpSearchItem>> SearchAsync(string query, int limit, CancellationToken cancellationToken)
            => Task.Run(() => SearchCore(query, limit, cancellationToken), cancellationToken);

        private IReadOnlyList<McpSearchItem> SearchCore(string query, int limit, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var scope = ScopedSearchQuery.Parse(query);
            if (_external is not null && scope.Scope is SearchScope.Applications or SearchScope.Windows)
                return _external.Search(scope, limit, token);
            return _session.Search(query, limit, token);
        }

        public Task<McpCommandResult> Run(string actionId, CancellationToken cancellationToken)
            => _external is not null && actionId?.StartsWith(McpExternalSearchSession.Prefix, StringComparison.Ordinal) == true
                ? _external.Run(actionId, cancellationToken) : _session.Run(actionId, cancellationToken);

        public IReadOnlyList<ActionInfo> SearchByName(string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword))
                return Array.Empty<ActionInfo>();

            var trimmed = keyword.Trim();
            var tokens = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var results = new List<ActionInfo>();

            foreach (var (data, tableName) in _db.GetAllButtons())
            {
                if (data.ActionType is not ActionType actionType)
                    continue;

                var title = data.Title ?? string.Empty;
                if (IsMatch(title, trimmed, tokens))
                {
                    results.Add(new ActionInfo(data.ButtonID, title, tableName, actionType));
                }
            }

            return results;
        }

        private static bool IsMatch(string title, string keyword, string[] tokens)
        {
            if (title.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                return true;

            var initials = GetInitials(title);
            if (initials.Length > 0 &&
                string.Equals(initials, keyword.Replace(" ", string.Empty), StringComparison.OrdinalIgnoreCase))
                return true;

            return tokens.Length > 1 &&
                   tokens.All(t => title.Contains(t, StringComparison.OrdinalIgnoreCase));
        }

        private static string GetInitials(string title)
        {
            var words = title.Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries);
            var chars = words
                .Where(w => w.Length > 0 && char.IsAsciiLetter(w[0]))
                .Select(w => char.ToLowerInvariant(w[0]));

            return new string(chars.ToArray());
        }

        public ActionInfo? GetById(int buttonId, string tableName)
        {
            if (buttonId <= 0 || string.IsNullOrWhiteSpace(tableName))
                return null;

            if (!_db.TableExists(tableName))
                return null;

            var data = _db.GetButtonDataByID(buttonId, tableName);
            if (data is null || data.ActionType is not ActionType actionType)
                return null;

            return new ActionInfo(
                data.ButtonID,
                data.Title,
                tableName,
                actionType);
        }

        public async Task<ActionRunResult> RunAsync(int buttonId, string tableName)
        {
            if (buttonId <= 0 || string.IsNullOrWhiteSpace(tableName))
            {
                _onCallLogged?.Invoke($"#{buttonId}@{tableName}", "拦截", "参数无效");
                return new ActionRunResult(false, "参数无效：buttonId 必须大于 0 且 tableName 不能为空。");
            }

            if (!_db.TableExists(tableName))
            {
                _onCallLogged?.Invoke($"#{buttonId}@{tableName}", "失败", $"未找到数据表 '{tableName}'");
                return new ActionRunResult(false, $"未找到数据表 '{tableName}'。");
            }

            var data = _db.GetButtonDataByID(buttonId, tableName);
            if (data is null || data.ActionType is not ActionType actionType)
            {
                _onCallLogged?.Invoke($"#{buttonId}@{tableName}", "失败", "未找到有效动作");
                return new ActionRunResult(false, $"未找到表 '{tableName}' 中 ID 为 {buttonId} 的有效动作。");
            }

            if (IsBlockedActionType(actionType))
            {
                _onCallLogged?.Invoke(data.Title, "拦截", $"动作类型 '{actionType}' 被系统禁止");
                return new ActionRunResult(false, $"动作类型 '{actionType}' 不允许通过 MCP 执行。");
            }

            if (!Allowed(actionType) || !IsFileTargetAllowed(data) || !_isActionGranted(data))
            {
                _onCallLogged?.Invoke(data.Title, "拦截", $"动作类型 '{actionType}' 未在设置中启用");
                return new ActionRunResult(false, $"动作类型 '{actionType}' 当前未在 MCP 设置中启用。");
            }

            try
            {
                ActionManager actionManager = new();
                await actionManager.DoActionAsync(data, tableName, literalFileTargets: true);
                _onCallLogged?.Invoke(data.Title, "成功", $"表 '{tableName}' (ID: {buttonId})");
                return new ActionRunResult(true, $"已触发动作 '{data.Title}'。");
            }
            catch (Exception ex)
            {
                _onCallLogged?.Invoke(data.Title, "异常", ex.Message);
                return new ActionRunResult(false, $"执行动作时发生错误：{ex.Message}");
            }
        }

        internal static bool IsBlockedActionType(ActionType actionType) => actionType switch
        {
            ActionType.OpenFile or
            ActionType.OpenWebsite or
            ActionType.OpenUwpApp or
            ActionType.OpenUri => false,

            ActionType.LoadPlugin or
            ActionType.OpenActionPage => true,

            _ => true
        };

        // 多个目标与显式启动参数此前需要单独的
        // 高风险权限。不要通过普通类型授予这些权限。
        internal static bool IsFileTargetAllowed(ButtonData data)
        {
            if (string.Equals(data.Data1, "true", StringComparison.OrdinalIgnoreCase)) return false;
            if (data.ActionType == ActionType.OpenWebsite)
                return (string.IsNullOrEmpty(data.Data1) || int.TryParse(data.Data1, out int mode) && mode is >= 0 and <= 7) &&
                    !string.IsNullOrWhiteSpace(data.Location) && !data.Location.Any(char.IsWhiteSpace) &&
                    Uri.TryCreate(data.Location, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
            if (data.ActionType == ActionType.OpenUri)
                return !string.IsNullOrWhiteSpace(data.Location) && !data.Location.Any(char.IsWhiteSpace) &&
                    data.Location.Contains("://", StringComparison.Ordinal) &&
                    Uri.TryCreate(data.Location, UriKind.Absolute, out var protocol) && protocol.Scheme != "file";
            if (data.ActionType == ActionType.OpenUwpApp)
                return !string.IsNullOrWhiteSpace(data.Location) && data.Location.Contains('!') &&
                    data.Location.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '!');
            if (data.ActionType != ActionType.OpenFile) return true;
            try
            {
                var targets = FileTargets.Decode(data.Location);
                return targets.Count == 1 && string.IsNullOrEmpty(targets[0].Arguments) &&
                    string.IsNullOrEmpty(targets[0].WorkingDirectory) &&
                    System.IO.Path.IsPathFullyQualified(targets[0].Path) &&
                    (System.IO.File.Exists(targets[0].Path) || System.IO.Directory.Exists(targets[0].Path)) &&
                    (System.IO.Directory.Exists(targets[0].Path) || !new[] { ".lnk", ".url", ".bat", ".cmd", ".ps1" }
                        .Contains(System.IO.Path.GetExtension(targets[0].Path), StringComparer.OrdinalIgnoreCase)) &&
                    !targets[0].Path.Contains('"');
            }
            catch (Exception) { return false; }
        }
    }
}
