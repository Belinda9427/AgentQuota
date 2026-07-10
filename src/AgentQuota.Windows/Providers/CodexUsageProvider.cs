using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using AgentQuota.Windows.Models;
using AgentQuota.Windows.Services;

namespace AgentQuota.Windows.Providers;

public sealed class CodexUsageProvider : IUsageProvider, IDisposable
{
    private const string Accent = "#35C7A3";
    private const string ClientId = "app_EMoamEEZ73f0CkXaXp7hrann";
    private static readonly (string Id, string Label)[] MetricDefinitions =
    [
        ("codex.session", "5 小时"),
        ("codex.weekly", "周额度")
    ];

    private readonly HttpClient _http = ProviderHttp.CreateClient();

    public string Id => "codex";

    public async Task<ProviderSnapshot> RefreshAsync(CancellationToken cancellationToken)
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".codex", "auth.json");
        if (!File.Exists(path))
        {
            return Unavailable("未找到 Codex 登录信息");
        }

        try
        {
            var authText = await File.ReadAllTextAsync(path, cancellationToken);
            using var auth = JsonDocument.Parse(authText);
            if (!JsonValue.TryObject(auth.RootElement, "tokens", out var tokens))
            {
                return Unavailable("Codex 登录信息格式不可识别");
            }

            var accessToken = JsonValue.String(tokens, "access_token", "accessToken");
            var refreshToken = JsonValue.String(tokens, "refresh_token", "refreshToken");
            var accountId = JsonValue.String(tokens, "account_id", "accountId");
            if (string.IsNullOrEmpty(accessToken))
            {
                return Unavailable("Codex 尚未完成登录");
            }

            var response = await SendUsageAsync(accessToken, accountId, cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized && !string.IsNullOrEmpty(refreshToken))
            {
                response.Dispose();
                accessToken = await RefreshAccessTokenAsync(refreshToken, cancellationToken);
                response = await SendUsageAsync(accessToken, accountId, cancellationToken);
            }

            using (response)
            {
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    return Unavailable("Codex 登录已失效，请重新登录 Codex");
                }

                if (!response.IsSuccessStatusCode)
                {
                    return Unavailable($"Codex 查询失败（HTTP {(int)response.StatusCode}）");
                }

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                using var usage = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
                var metrics = ReadMetrics(usage.RootElement);
                var plan = FormatPlan(JsonValue.String(usage.RootElement, "plan_type"));
                return new ProviderSnapshot(Id, "Codex", "CX", Accent, plan, metrics,
                    DateTimeOffset.Now);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Unavailable("Codex 查询超时");
        }
        catch (HttpRequestException)
        {
            return Unavailable("无法连接 Codex 官方额度接口");
        }
        catch (JsonException)
        {
            return Unavailable("Codex 返回了无法识别的数据");
        }
        catch (IOException)
        {
            return Unavailable("无法读取 Codex 登录信息");
        }
    }

    private async Task<HttpResponseMessage> SendUsageAsync(string accessToken, string? accountId,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            "https://chatgpt.com/backend-api/wham/usage");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.ParseAdd("AgentQuotaWindows/0.1");
        if (!string.IsNullOrEmpty(accountId))
        {
            request.Headers.TryAddWithoutValidation("ChatGPT-Account-Id", accountId);
        }

        return await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    private async Task<string> RefreshAccessTokenAsync(string refreshToken, CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = ClientId,
            ["refresh_token"] = refreshToken
        });
        using var response = await _http.PostAsync("https://auth.openai.com/oauth/token", content,
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException("Codex refresh failed", null, response.StatusCode);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return JsonValue.String(json.RootElement, "access_token")
            ?? throw new JsonException("Missing access token");
    }

    private static IReadOnlyList<QuotaMetric> ReadMetrics(JsonElement root)
    {
        JsonElement rateLimit = default;
        JsonValue.TryObject(root, "rate_limit", out rateLimit);
        var session = ReadWindow(rateLimit, "primary_window", MetricDefinitions[0]);
        var weekly = ReadWindow(rateLimit, "secondary_window", MetricDefinitions[1]);
        return [session, weekly];
    }

    private static QuotaMetric ReadWindow(JsonElement rateLimit, string property,
        (string Id, string Label) definition)
    {
        if (!JsonValue.TryObject(rateLimit, property, out var window))
        {
            return new QuotaMetric(definition.Id, definition.Label, null);
        }

        var reset = JsonValue.Date(window, "reset_at");
        if (reset is null && JsonValue.Number(window, "reset_after_seconds") is { } seconds)
        {
            reset = DateTimeOffset.Now.AddSeconds(seconds);
        }

        return new QuotaMetric(definition.Id, definition.Label,
            JsonValue.Number(window, "used_percent"), reset);
    }

    private static string? FormatPlan(string? value) => value?.ToLowerInvariant() switch
    {
        "prolite" => "Pro 5x",
        "pro" => "Pro 20x",
        null or "" => null,
        _ => value.Replace('_', ' ')
    };

    private static ProviderSnapshot Unavailable(string error) =>
        ProviderSnapshot.Unavailable("codex", "Codex", "CX", Accent, MetricDefinitions, error);

    public void Dispose() => _http.Dispose();
}
