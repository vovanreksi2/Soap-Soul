using System.Net;
using System.Text;
using SoapAndSoul.Api.Sites;

namespace SoapAndSoul.Api.Tests;

/// <summary>
/// Stands in for aromasoap.com.ua: serves the fixture pages (<c>Fixtures/aromasoap</c>, built to the shapes the reader expects)
/// and nothing else, so a test never reaches the network. Pages can be replaced or made to fail per test.
/// </summary>
public sealed class FakeSite : HttpMessageHandler
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Fixtures", "aromasoap");

    private readonly Dictionary<string, Func<HttpResponseMessage>> _routes = [];
    private readonly List<string> _requests = [];
    private readonly List<string> _userAgents = [];

    /// <summary>The fixture site: the five category pages and the product pages of the molds that need one.</summary>
    public FakeSite() => Reset();

    /// <summary>Back to the fixture pages, forgetting what tests replaced and the requests counted.</summary>
    public FakeSite Reset()
    {
        lock (_routes) _routes.Clear();
        lock (_requests) _requests.Clear();
        lock (_userAgents) _userAgents.Clear();
        foreach (var (slug, file) in new[]
        {
            ("silikonovye-formochki", "molds.html"), ("osnova-dlya-myla", "soap-bases.html"), ("krasiteli-glittery-pigmenty", "pigments.html"),
            ("otdushki-aromatizatory", "fragrances.html"), ("ekstrakty", "extracts.html"),
        })
            Page(CategoryUrl(slug), Fixture(file));
        foreach (var card in AromasoapReader.ParseListing(Fixture("molds.html")))
            if (File.Exists(Path.Combine(Folder, $"mold-{card.Id}.html"))) Page(card.Url, Fixture($"mold-{card.Id}.html"));
        return this;
    }

    public static string CategoryUrl(string slug) => $"{AromasoapReader.BaseUrl}ua/{slug}/page-all.html";

    public static string Fixture(string file) => File.ReadAllText(Path.Combine(Folder, file), Encoding.UTF8);

    public static string FixturePath(string file) => Path.Combine(Folder, file);

    /// <summary>How many requests reached the site (every URL counted).</summary>
    public int RequestCount
    {
        get { lock (_requests) return _requests.Count; }
    }

    /// <summary>The User-Agent of every request.</summary>
    public IReadOnlyList<string> UserAgents
    {
        get { lock (_userAgents) return [.. _userAgents]; }
    }

    public IReadOnlyList<string> Requests
    {
        get { lock (_requests) return [.. _requests]; }
    }

    /// <summary>Serves <paramref name="html"/> at the URL (replacing what was there).</summary>
    public FakeSite Page(string url, string html) => Route(url, () => Respond(HttpStatusCode.OK, html));

    /// <summary>Answers the URL with a status instead (500, 404, 302 …).</summary>
    public FakeSite Status(string url, HttpStatusCode status) => Route(url, () => Respond(status, ""));

    /// <summary>Makes the request for the URL throw (a timeout is a <see cref="TaskCanceledException"/>).</summary>
    public FakeSite Throw(string url, Func<Exception> exception) => Route(url, () => throw exception());

    /// <summary>Answers the URL with a page larger than the reader accepts.</summary>
    public FakeSite Oversize(string url) =>
        Route(url, () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[SiteSetup.MaxResponseBytes + 1]) });

    /// <summary>Makes every request fail with this status (a site that is down).</summary>
    public FakeSite Down(HttpStatusCode status = HttpStatusCode.InternalServerError)
    {
        foreach (var url in _routes.Keys.ToList()) Status(url, status);
        return this;
    }

    private FakeSite Route(string url, Func<HttpResponseMessage> response)
    {
        lock (_routes) _routes[url] = response;
        return this;
    }

    private static HttpResponseMessage Respond(HttpStatusCode status, string html) =>
        new(status) { Content = new StringContent(html, Encoding.UTF8, "text/html") };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.AbsoluteUri;
        lock (_requests) _requests.Add(url);
        lock (_userAgents) _userAgents.Add(request.Headers.UserAgent.ToString());
        Func<HttpResponseMessage>? route;
        lock (_routes) _routes.TryGetValue(url, out route);
        return Task.FromResult(route?.Invoke() ?? Respond(HttpStatusCode.NotFound, ""));
    }
}
