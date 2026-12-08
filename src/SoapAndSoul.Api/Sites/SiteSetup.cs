using System.Net.Http.Headers;

namespace SoapAndSoul.Api.Sites;

public static class SiteSetup
{
    /// <summary>The longest wait for one request to a site.</summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>A page larger than this is refused (the site is a source of untrusted text).</summary>
    public const long MaxResponseBytes = 32 * 1024 * 1024;

    /// <summary>
    /// Registers a site reader with its own HTTP client: a fixed address, no automatic redirects (an answer other than 2xx is a
    /// failure), a timeout and a size cap, and a generic User-Agent. Adding a site is one class plus one call here.
    /// </summary>
    public static IServiceCollection AddSiteReader<T>(this IServiceCollection services, string baseUrl) where T : class, ISiteReader
    {
        services.AddHttpClient<T>(client =>
            {
                client.BaseAddress = new Uri(baseUrl);
                client.Timeout = RequestTimeout;
                client.MaxResponseContentBufferSize = MaxResponseBytes;
                client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SoapAndSoul", "1.0"));
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddTransient<ISiteReader>(sp => sp.GetRequiredService<T>());
        return services;
    }
}
