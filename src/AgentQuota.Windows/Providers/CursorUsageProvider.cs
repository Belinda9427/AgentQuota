using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AgentQuota.Windows.Models;
using AgentQuota.Windows.Services;

namespace AgentQuota.Windows.Providers;

public sealed class CursorUsageProvider : IUsageProvider, IDisposable
{
    private const string Accent = "#55A7FF";
    private const string ClientId = "KbZUR41cY7W6zRSdpSUJ7I7mLYBKOCmB";
    private const string AccessTokenKey = "cursorAuth/accessToken";
    private const string RefreshTokenKey = "cursorAuth/refreshToken";
    private static readonly (string Id, string Label)[] MetricDefinitions =
    [
        ("cursor.cycle", "账期额度"),
        ("cursor.api", "API 额度"),
        ("cursor.auto", "Auto 额度")
    ];

    private readonly HttpClient _http = ProviderHttp.CreateClient();

    public string Id => "cursor";

    public async Task<ProviderSnapshot> RefreshAsync(CancellationToken cancellationToken)
    {
        var databasePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Cursor", "User", "globalStorage", "state.vscdb");
        if (!File.Exists(databasePath))
        {
            return Unavailable("未找到 Cursor 本地状态数据库");
        }

        try
        {
            var accessToken = NormalizeStoredValue(WindowsSqliteReader.QuerySingleValue(databasePath, AccessTokenKey));
            var refreshToken = NormalizeStoredValue(WindowsSqliteReader.QuerySingleValue(databasePath, RefreshTokenKey));
            if (string.IsNullOrEmpty(accessToken))
            {
                return Unavailable("Cursor 尚未完成登录");
            }

            var usageResponse = await SendConnectAsync(
                "https://api2.cursor.sh/aiserver.v1.DashboardService/GetCurrentPeriodUsage",
                accessToken, cancellationToken);

            if (usageResponse.StatusCode == HttpStatusCode.Unauthorized && !string.IsNullOrEmpty(refreshToken))
            {
                usageResponse.Dispose();
                accessToken = await RefreshAccessTokenAsync(refreshToken, cancellationToken);
                usageResponse = await SendConnectAsync(
                    "https://api2.cursor.sh/aiserver.v1.DashboardService/GetCurrentPeriodUsage",
                    accessToken, cancellationToken);
            }

            using (usageResponse)
            {
                if (usageResponse.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    return Unavailable("Cursor 登录已失效，请在 Cursor 中重新登录");
                }

                if (!usageResponse.IsSuccessStatusCode)
                {
                    return Unavailable($"Cursor 查询失败（HTTP {(int)usageResponse.StatusCode}）");
                }

                await using var usageStream = await usageResponse.Content.ReadAsStreamAsync(cancellationToken);
                using var usage = await JsonDocument.ParseAsync(usageStream, cancellationToken: cancellationToken);
                var plan = await ReadPlanAsync(accessToken, cancellationToken);
                var metrics = ReadMetrics(usage.RootElement);
                return new ProviderSnapshot(Id, "Cursor", "CU", Accent, plan, metrics,
                    DateTimeOffset.Now);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Unavailable("Cursor 查询超时");
        }
        catch (HttpRequestException)
        {
            return Unavailable("无法连接 Cursor 官方额度接口");
        }
        catch (JsonException)
        {
            return Unavailable("Cursor 返回了无法识别的数据");
        }
    }

    private async Task<HttpResponseMessage> SendConnectAsync(string url, string accessToken,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.TryAddWithoutValidation("Connect-Protocol-Version", "1");
        request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        return await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    private async Task<string> RefreshAccessTokenAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Serialize(new
        {
            grant_type = "refresh_token",
            client_id = ClientId,
            refresh_token = refreshToken
        });
        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync("https://api2.cursor.sh/oauth/token", content,
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException("Cursor refresh failed", null, response.StatusCode);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return JsonValue.String(json.RootElement, "access_token", "accessToken")
            ?? throw new JsonException("Missing access token");
    }

    private async Task<string?> ReadPlanAsync(string accessToken, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await SendConnectAsync(
                "https://api2.cursor.sh/aiserver.v1.DashboardService/GetPlanInfo",
                accessToken, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return JsonValue.TryObject(json.RootElement, "planInfo", out var planInfo)
                ? JsonValue.String(planInfo, "planName")
                : null;
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyList<QuotaMetric> ReadMetrics(JsonElement root)
    {
        var reset = JsonValue.Date(root, "billingCycleEnd");
        if (!JsonValue.TryObject(root, "planUsage", out var planUsage))
        {
            return MetricDefinitions.Select(metric => new QuotaMetric(metric.Id, metric.Label, null)).ToArray();
        }

        var totalUsed = JsonValue.Number(planUsage, "totalPercentUsed");
        if (totalUsed is null && JsonValue.Number(planUsage, "limit") is { } limit && limit > 0)
        {
            var remaining = JsonValue.Number(planUsage, "remaining") ?? limit;
            totalUsed = Math.Clamp((limit - remaining) / limit * 100d, 0d, 100d);
        }

        return
        [
            new QuotaMetric(MetricDefinitions[0].Id, MetricDefinitions[0].Label, totalUsed, reset),
            new QuotaMetric(MetricDefinitions[1].Id, MetricDefinitions[1].Label,
                JsonValue.Number(planUsage, "apiPercentUsed"), reset),
            new QuotaMetric(MetricDefinitions[2].Id, MetricDefinitions[2].Label,
                JsonValue.Number(planUsage, "autoPercentUsed"), reset)
        ];
    }

    private static string? NormalizeStoredValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (value[0] == '"')
        {
            try
            {
                return JsonSerializer.Deserialize<string>(value)?.Trim();
            }
            catch (JsonException)
            {
                return null;
            }
        }

        return value.Trim();
    }

    private static ProviderSnapshot Unavailable(string error) =>
        ProviderSnapshot.Unavailable("cursor", "Cursor", "CU", Accent, MetricDefinitions, error);

    public void Dispose() => _http.Dispose();
}
