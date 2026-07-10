using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using AgentQuota.Windows.Models;
using AgentQuota.Windows.Services;

namespace AgentQuota.Windows.Providers;

public sealed class ClaudeUsageProvider : IUsageProvider, IDisposable
{
    private const string Accent = "#E8795F";
    private static readonly (string Id, string Label)[] MetricDefinitions =
    [
        ("claude.session", "5 小时"),
        ("claude.weekly", "周额度"),
        ("claude.fable", "Fable 周额度")
    ];

    private readonly HttpClient _http = ProviderHttp.CreateClient();

    public string Id => "claude";

    public async Task<ProviderSnapshot> RefreshAsync(CancellationToken cancellationToken)
    {
        var desktop = await Task.Run(ClaudeDesktopUsageReader.TryReadLive, cancellationToken);
        if (desktop is not null)
        {
            return FromDesktop(desktop);
        }

        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".claude", ".credentials.json");

        if (!File.Exists(path))
        {
            return FromHistoryOrUnavailable("未能从 Claude Desktop 读取实时额度；未触发登录");
        }

        try
        {
            var credentialsText = await File.ReadAllTextAsync(path, cancellationToken);
            using var credentials = JsonDocument.Parse(credentialsText);
            if (!JsonValue.TryObject(credentials.RootElement, "claudeAiOauth", out var oauth))
            {
                return FromHistoryOrUnavailable("Claude 登录信息格式不可识别");
            }

            var accessToken = JsonValue.String(oauth, "accessToken", "access_token");
            if (string.IsNullOrEmpty(accessToken))
            {
                return FromHistoryOrUnavailable("Claude Code 凭据不可用；未触发登录");
            }


            var expiresAt = JsonValue.Number(oauth, "expiresAt", "expires_at");
            if (expiresAt is not null)
            {
                var expiresAtMilliseconds = expiresAt.Value < 10_000_000_000d
                    ? expiresAt.Value * 1000d
                    : expiresAt.Value;
                if (expiresAtMilliseconds <= DateTimeOffset.Now.ToUnixTimeMilliseconds())
                {
                    return FromHistoryOrUnavailable("Claude Code 凭据已过期；本软件未触发重新登录");
                }
            }

            var plan = FormatPlan(JsonValue.String(oauth, "subscriptionType", "subscription_type"),
                JsonValue.String(oauth, "rateLimitTier", "rate_limit_tier"));

            using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.anthropic.com/api/oauth/usage");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.TryAddWithoutValidation("anthropic-beta", "oauth-2025-04-20");
            request.Headers.UserAgent.ParseAdd("claude-code/2.1.69");

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
            {
                return FromHistoryOrUnavailable("Claude Code 凭据已失效；本软件未触发重新登录");
            }

            if ((int)response.StatusCode == 429)
            {
                return FromHistoryOrUnavailable("Claude 暂时限制了额度查询，请稍后再试");
            }

            if (!response.IsSuccessStatusCode)
            {
                return FromHistoryOrUnavailable($"Claude 查询失败（HTTP {(int)response.StatusCode}）");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var usage = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var metrics = ParseUsage(usage.RootElement);

            return new ProviderSnapshot(Id, "Claude", "CL", Accent, AppendSurfaces(plan), metrics,
                DateTimeOffset.Now);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Unavailable("Claude 查询超时");
        }
        catch (HttpRequestException)
        {
            return Unavailable("无法连接 Claude 官方额度接口");
        }
        catch (JsonException)
        {
            return FromHistoryOrUnavailable("Claude 返回了无法识别的数据");
        }
        catch (IOException)
        {
            return FromHistoryOrUnavailable("无法读取 Claude 登录信息");
        }
    }

    internal static IReadOnlyList<QuotaMetric> ParseUsage(JsonElement root) =>
    [
        ReadWindow(root, "five_hour", MetricDefinitions[0]),
        ReadWindow(root, "seven_day", MetricDefinitions[1]),
        ReadFableWindow(root)
    ];

    private static QuotaMetric ReadWindow(JsonElement root, string property,
        (string Id, string Label) definition)
    {
        if (!JsonValue.TryObject(root, property, out var window))
        {
            return new QuotaMetric(definition.Id, definition.Label, null);
        }

        return new QuotaMetric(
            definition.Id,
            definition.Label,
            JsonValue.Number(window, "utilization"),
            JsonValue.Date(window, "resets_at"));
    }

    private static QuotaMetric ReadFableWindow(JsonElement root)
    {
        if (root.TryGetProperty("limits", out var limits) && limits.ValueKind == JsonValueKind.Array)
        {
            foreach (var limit in limits.EnumerateArray())
            {
                if (limit.ValueKind != JsonValueKind.Object ||
                    !JsonValue.TryObject(limit, "scope", out var scope) ||
                    !JsonValue.TryObject(scope, "model", out var model))
                {
                    continue;
                }

                var displayName = JsonValue.String(model, "display_name");
                if (displayName?.Contains("Fable", StringComparison.OrdinalIgnoreCase) == true)
                {
                    return new QuotaMetric(MetricDefinitions[2].Id, MetricDefinitions[2].Label,
                        JsonValue.Number(limit, "percent"), JsonValue.Date(limit, "resets_at"));
                }
            }
        }

        return ReadWindow(root, "seven_day_fable", MetricDefinitions[2]);
    }

    private static ProviderSnapshot FromDesktop(ClaudeDesktopUsage usage) =>
        new("claude", "Claude", "CL", Accent, "Claude App + Code",
        [
            new QuotaMetric(MetricDefinitions[0].Id, MetricDefinitions[0].Label, usage.FiveHourUsed),
            new QuotaMetric(MetricDefinitions[1].Id, MetricDefinitions[1].Label, usage.WeeklyUsed),
            new QuotaMetric(MetricDefinitions[2].Id, MetricDefinitions[2].Label, usage.FableWeeklyUsed)
        ], usage.UpdatedAt,
        usage.IsComplete ? null : "Claude Desktop 只返回了部分额度；不会用消费金额代替剩余额度",
        usage.IsCached);

    private static ProviderSnapshot FromHistoryOrUnavailable(string error)
    {
        var history = ClaudeDesktopUsageReader.TryReadFreshHistory(DateTimeOffset.Now);
        return history is null ? Unavailable(error) : FromDesktop(history);
    }

    private static string AppendSurfaces(string? plan) =>
        string.IsNullOrWhiteSpace(plan) ? "Claude App + Code" : $"{plan} · App + Code";

    private static string? FormatPlan(string? subscriptionType, string? tier)
    {
        if (string.IsNullOrWhiteSpace(subscriptionType))
        {
            return null;
        }

        var plan = char.ToUpperInvariant(subscriptionType[0]) + subscriptionType[1..].ToLowerInvariant();
        if (!string.IsNullOrEmpty(tier))
        {
            var multiplier = System.Text.RegularExpressions.Regex.Match(tier, @"\d+x",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase).Value;
            if (!string.IsNullOrEmpty(multiplier))
            {
                plan += $" {multiplier}";
            }
        }

        return plan;
    }

    private static ProviderSnapshot Unavailable(string error) =>
        ProviderSnapshot.Unavailable("claude", "Claude", "CL", Accent, MetricDefinitions, error);

    public void Dispose() => _http.Dispose();
}
