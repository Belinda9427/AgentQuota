using System.Net.Http;

namespace AgentQuota.Windows.Providers;

internal static class ProviderHttp
{
    public static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        };

        return new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
    }
}
