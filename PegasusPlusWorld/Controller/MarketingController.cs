using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using PegasusPlusWorld.Models.ViewModels;

namespace PegasusPlusWorld.Controllers
{
    public class MarketingController : Controller
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private static readonly MemoryCache _mediaCache = new(new MemoryCacheOptions
        {
            SizeLimit = 150 * 1024 * 1024 // 150 MB cap for images in RAM
        });

        private static readonly MemoryCache _apiCache = new(new MemoryCacheOptions
        {
            SizeLimit = 500
        });

        private const int MaxCacheableImageBytes = 4 * 1024 * 1024; // 4 MB per image

        private sealed record CachedMedia(byte[] Bytes, string ContentType, string ETag);

        public MarketingController(IHttpClientFactory httpClientFactory)
        {
            _httpClientFactory = httpClientFactory;
        }

        // URL:  http://192.168.0.88:8080/Marketing/SeriesMarketing?bcNo=SER%2F2627%2F0361
        [HttpGet("/SeriesMarketing")]
        [HttpGet("/Marketing/SeriesMarketing")]
        [AllowAnonymous]
        public async Task<IActionResult> SeriesMarketing([FromQuery] string bcNo, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(bcNo))
                return BadRequest("BcNo is required.");

            var bypassCache = Request.Query["refresh"] == "1";
            var cacheKey = $"series:{bcNo.Trim().ToUpperInvariant()}";

            if (!bypassCache && _apiCache.TryGetValue(cacheKey, out SeriesMarketingViewModel? cachedVm) && cachedVm != null)
                return View("~/Pages/SeriesMarketing.cshtml", cachedVm);

            var client = _httpClientFactory.CreateClient("PemsClient");
            var url = $"/api/public/series-marketing?bcNo={Uri.EscapeDataString(bcNo.Trim())}";

            try
            {
                using var response = await client.GetAsync(url, ct);

                if (response.StatusCode == HttpStatusCode.NotFound)
                    return NotFound($"Series '{bcNo.Trim()}' not found.");

                if (!response.IsSuccessStatusCode)
                    return StatusCode((int)response.StatusCode, "Unable to load series details from PEMS.");

                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                var vm = await JsonSerializer.DeserializeAsync<SeriesMarketingViewModel>(stream, _jsonOptions, ct);

                if (vm == null)
                    return NotFound($"Series '{bcNo.Trim()}' returned empty data.");

                RewritePemsUrls(vm, client.BaseAddress);

                _apiCache.Set(cacheKey, vm, new MemoryCacheEntryOptions
                {
                    Size = 1,
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(3)
                });

                return View("~/Pages/SeriesMarketing.cshtml", vm);
            }
            catch (HttpRequestException)
            {
                return StatusCode(StatusCodes.Status502BadGateway, "Unable to reach PEMS server.");
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                return StatusCode(StatusCodes.Status504GatewayTimeout, "PEMS server timed out.");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return new EmptyResult();
            }
        }

        // Proxies: /Marketing/GetAssetFile?seriesId=...&titleId=...&category=...
        [HttpGet("/Marketing/GetAssetFile")]
        [AllowAnonymous]
        [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> GetAssetFile(int seriesId, int? titleId, string category, int? w, CancellationToken ct)
        {
            var client = _httpClientFactory.CreateClient("PemsClient");
            var query = $"/Marketing/GetAssetFile?seriesId={seriesId}" +
                        (titleId.HasValue ? $"&titleId={titleId.Value}" : "") +
                        $"&category={Uri.EscapeDataString(category ?? string.Empty)}" +
                        (w.HasValue ? $"&w={w.Value}" : "");

            if (w.HasValue)
                Response.Headers["Cache-Control"] = "public, max-age=31536000, immutable";

            return await ProxyStreamAsync(client, query, ct);
        }

        // Proxies: /Marketing/GetBrandLogo?brandId=...
        [HttpGet("/Marketing/GetBrandLogo")]
        [AllowAnonymous]
        [ResponseCache(Duration = 86400, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> GetBrandLogo(int brandId, CancellationToken ct)
        {
            if (brandId <= 0)
                return BadRequest();

            var client = _httpClientFactory.CreateClient("PemsClient");
            var query = $"/Marketing/GetBrandLogo?brandId={brandId}";

            return await ProxyStreamAsync(client, query, ct);
        }

        // Proxies: /Marketing/GetCreativeMedia?fileId=...
        [HttpGet("/Marketing/GetCreativeMedia")]
        [AllowAnonymous]
        [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> GetCreativeMedia(int fileId, CancellationToken ct)
        {
            var client = _httpClientFactory.CreateClient("PemsClient");
            var query = $"/Marketing/GetCreativeMedia?fileId={fileId}";

            return await ProxyStreamAsync(client, query, ct);
        }

        // Proxies any static/other PEMS image path over HTTPS: /Marketing/ProxyMedia?path=/uploads/...
        [HttpGet("/Marketing/ProxyMedia")]
        [AllowAnonymous]
        [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> ProxyMedia([FromQuery] string path, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(path) || !path.StartsWith("/") || path.StartsWith("//"))
                return BadRequest("Invalid media path.");

            var client = _httpClientFactory.CreateClient("PemsClient");
            return await ProxyStreamAsync(client, path, ct);
        }

        private static void RewritePemsUrls(SeriesMarketingViewModel vm, Uri? pemsBaseUri)
        {
            vm.BrandLogoUrl = ToProxyUrl(vm.BrandLogoUrl, pemsBaseUri);
            vm.TitlesInSeriesImageUrl = ToProxyUrl(vm.TitlesInSeriesImageUrl, pemsBaseUri);

            if (!vm.IsSeriesTrailerYouTube)
                vm.SeriesTrailerUrl = ToProxyUrl(vm.SeriesTrailerUrl, pemsBaseUri);

            if (vm.SeriesAssets != null)
            {
                foreach (var asset in vm.SeriesAssets)
                    asset.Url = ToProxyUrl(asset.Url, pemsBaseUri) ?? asset.Url;
            }

            if (vm.Titles != null)
            {
                foreach (var title in vm.Titles)
                {
                    title.CoverUrl = ToProxyUrl(title.CoverUrl, pemsBaseUri);

                    if (title.Assets != null)
                    {
                        foreach (var asset in title.Assets)
                            asset.Url = ToProxyUrl(asset.Url, pemsBaseUri) ?? asset.Url;
                    }

                    if (title.Videos != null)
                    {
                        foreach (var video in title.Videos)
                        {
                            if (!video.IsYouTube)
                                video.Url = ToProxyUrl(video.Url, pemsBaseUri) ?? video.Url;
                        }
                    }
                }
            }
        }

        private static string? ToProxyUrl(string? rawUrl, Uri? pemsBaseUri)
        {
            if (string.IsNullOrWhiteSpace(rawUrl))
                return rawUrl;

            var cleaned = rawUrl.Trim().Replace('\\', '/');

            static bool IsDirectProxyRoute(string p) =>
                p.StartsWith("/Marketing/GetAssetFile", StringComparison.OrdinalIgnoreCase) ||
                p.StartsWith("/Marketing/GetCreativeMedia", StringComparison.OrdinalIgnoreCase) ||
                p.StartsWith("/Marketing/GetBrandLogo", StringComparison.OrdinalIgnoreCase);

            // Case 1: Absolute URL
            if (Uri.TryCreate(cleaned, UriKind.Absolute, out var uri))
            {
                var isPemsHost = pemsBaseUri != null &&
                                 string.Equals(uri.Host, pemsBaseUri.Host, StringComparison.OrdinalIgnoreCase) &&
                                 uri.Port == pemsBaseUri.Port;

                if (isPemsHost || uri.Scheme == Uri.UriSchemeHttp)
                {
                    var pathAndQuery = uri.PathAndQuery;
                    return IsDirectProxyRoute(pathAndQuery)
                        ? pathAndQuery
                        : $"/Marketing/ProxyMedia?path={Uri.EscapeDataString(pathAndQuery)}";
                }

                return cleaned;
            }

            // Case 2: Relative path from PEMS
            if (!cleaned.StartsWith("/"))
                cleaned = "/" + cleaned;

            return IsDirectProxyRoute(cleaned)
                ? cleaned
                : $"/Marketing/ProxyMedia?path={Uri.EscapeDataString(cleaned)}";
        }

        private async Task<IActionResult> ProxyStreamAsync(HttpClient client, string relativeUrl, CancellationToken ct)
        {
            var isRangeRequest = Request.Headers.ContainsKey("Range");
            var isResized = relativeUrl.Contains("w=", StringComparison.OrdinalIgnoreCase);
            var cacheControl = isResized
                ? "public, max-age=31536000, immutable"
                : "public, max-age=86400";

            // Serve immediately from RAM cache if already fetched
            if (!isRangeRequest && _mediaCache.TryGetValue(relativeUrl, out CachedMedia? cached) && cached != null)
            {
                Response.Headers["Cache-Control"] = cacheControl;
                Response.Headers["ETag"] = cached.ETag;

                if (string.Equals(Request.Headers.IfNoneMatch.ToString(), cached.ETag, StringComparison.Ordinal))
                    return StatusCode(StatusCodes.Status304NotModified);

                return File(cached.Bytes, cached.ContentType);
            }

            using var req = new HttpRequestMessage(HttpMethod.Get, relativeUrl);

            if (Request.Headers.TryGetValue("Range", out var rangeHeader))
                req.Headers.TryAddWithoutValidation("Range", rangeHeader.ToString());

            HttpResponseMessage resp;
            try
            {
                Console.WriteLine($"[IMG PROXY] Requesting: {client.BaseAddress}{relativeUrl}");
                resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            }
            catch (HttpRequestException ex)
            {
                Console.WriteLine($"[IMG PROXY ERROR] HttpRequestException for {relativeUrl}: {ex.Message} | Inner: {ex.InnerException?.Message}");
                return StatusCode(StatusCodes.Status502BadGateway);
            }
            catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
            {
                Console.WriteLine($"[IMG PROXY ERROR] Timeout for {relativeUrl}: {ex.Message}");
                return StatusCode(StatusCodes.Status504GatewayTimeout);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return new EmptyResult();
            }

            var contentType = resp.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
            var finalUri = resp.RequestMessage?.RequestUri?.ToString();

            if (!resp.IsSuccessStatusCode && resp.StatusCode != HttpStatusCode.PartialContent)
            {
                var body = await resp.Content.ReadAsStringAsync(ct);
                Console.WriteLine($"[IMG PROXY ERROR] Status {(int)resp.StatusCode} ({resp.StatusCode}) | FinalUrl: {finalUri} | Body: {body[..Math.Min(body.Length, 300)]}");
                var status = (int)resp.StatusCode;
                resp.Dispose();
                return StatusCode(status);
            }

            if (contentType.Equals("text/html", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine($"[IMG PROXY ERROR] Got text/html instead of image (likely PEMS login redirect) | FinalUrl: {finalUri}");
                resp.Dispose();
                return StatusCode(StatusCodes.Status401Unauthorized, "PEMS returned HTML instead of an image.");
            }

            Console.WriteLine($"[IMG PROXY OK] {(int)resp.StatusCode} | {contentType} | {relativeUrl}");

            // Buffer & cache images up to 4 MB in RAM so repeat loads are instant
            var contentLen = resp.Content.Headers.ContentLength;
            if (!isRangeRequest
                && resp.StatusCode == HttpStatusCode.OK
                && contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                && (!contentLen.HasValue || contentLen.Value <= MaxCacheableImageBytes))
            {
                using (resp)
                {
                    var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
                    var etag = $"\"{bytes.Length:x}-{Convert.ToHexString(SHA256.HashData(bytes))[..12]}\"";

                    if (bytes.Length <= MaxCacheableImageBytes)
                    {
                        _mediaCache.Set(relativeUrl, new CachedMedia(bytes, contentType, etag), new MemoryCacheEntryOptions
                        {
                            Size = bytes.Length,
                            SlidingExpiration = TimeSpan.FromHours(2),
                            AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(12)
                        });
                    }

                    Response.Headers["Cache-Control"] = cacheControl;
                    Response.Headers["ETag"] = etag;

                    if (string.Equals(Request.Headers.IfNoneMatch.ToString(), etag, StringComparison.Ordinal))
                        return StatusCode(StatusCodes.Status304NotModified);

                    return File(bytes, contentType);
                }
            }

            Response.StatusCode = (int)resp.StatusCode;

            if (resp.Content.Headers.ContentLength.HasValue)
                Response.ContentLength = resp.Content.Headers.ContentLength.Value;

            if (resp.Content.Headers.ContentRange != null)
                Response.Headers["Content-Range"] = resp.Content.Headers.ContentRange.ToString();

            if (resp.Headers.AcceptRanges.Any())
                Response.Headers["Accept-Ranges"] = string.Join(", ", resp.Headers.AcceptRanges);

            if (resp.Content.Headers.ContentDisposition != null)
                Response.Headers["Content-Disposition"] = resp.Content.Headers.ContentDisposition.ToString();

            HttpContext.Response.RegisterForDispose(resp);
            var stream = await resp.Content.ReadAsStreamAsync(ct);

            return new FileStreamResult(stream, contentType);
        }

        private static string? WithThumbWidth(string? url, int width)
        {
            if (string.IsNullOrWhiteSpace(url))
                return url;

            if ((url.StartsWith("/Marketing/GetAssetFile", StringComparison.OrdinalIgnoreCase) ||
                 url.StartsWith("/Marketing/GetSeriesOverviewImage", StringComparison.OrdinalIgnoreCase))
                && !url.Contains("w=", StringComparison.OrdinalIgnoreCase))
            {
                return url + (url.Contains('?') ? "&" : "?") + "w=" + width;
            }

            return url;
        }

        // URL: https://www.pegasusworld.com/Series
        [HttpGet("/Series")]
        [HttpGet("/Marketing/AllSeries")]
        [AllowAnonymous]
        public async Task<IActionResult> AllSeries(CancellationToken ct)
        {
            var vm = new AllSeriesViewModel();
            var bypassCache = Request.Query["refresh"] == "1";
            const string allSeriesCacheKey = "all-series-list";

            Response.Headers["Cache-Control"] = bypassCache
                ? "no-store"
                : "public, max-age=120";

            if (!bypassCache && _apiCache.TryGetValue(allSeriesCacheKey, out List<SeriesListItemViewModel>? cachedItems) && cachedItems != null)
            {
                vm.Series = cachedItems;
                return View("~/Pages/AllSeries.cshtml", vm);
            }

            var client = _httpClientFactory.CreateClient("PemsClient");

            const string url = "/api/public/series-list";

            try
            {
                using var response = await client.GetAsync(url, ct);

                if (!response.IsSuccessStatusCode)
                {
                    vm.ErrorMessage = $"Unable to load series list from PEMS (HTTP {(int)response.StatusCode}).";
                    return View("~/Pages/AllSeries.cshtml", vm);
                }

                var rawJson = await response.Content.ReadAsStringAsync(ct);

                Console.WriteLine($"[ALL SERIES] Raw JSON sample: {rawJson[..Math.Min(rawJson.Length, 400)]}");
                System.Diagnostics.Debug.WriteLine($"[ALL SERIES] Raw JSON sample: {rawJson[..Math.Min(rawJson.Length, 400)]}");

                var items = JsonSerializer.Deserialize<List<SeriesListItemViewModel>>(rawJson, _jsonOptions)
                            ?? new List<SeriesListItemViewModel>();

                Console.WriteLine($"[ALL SERIES] Count={items.Count}");
                System.Diagnostics.Debug.WriteLine($"[ALL SERIES] Count={items.Count}");

                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    if (item == null) continue;

                    var rawImg = item.CoverImageUrl
                        ?? item.TitlesInSeriesImageUrl
                        ?? item.CoverUrl
                        ?? item.ImageUrl
                        ?? item.ThumbnailUrl;

                    var proxyUrl = ToProxyUrl(rawImg, client.BaseAddress);
                    item.CoverImageUrl = WithThumbWidth(proxyUrl, 480);

                    if (i < 3)
                    {
                        var msg = $"[ALL SERIES ITEM {i}] BcNo={item.BcNo} | RawImg='{rawImg ?? "NULL"}' | ProxyUrl='{item.CoverImageUrl ?? "NULL"}'";
                        Console.WriteLine(msg);
                        System.Diagnostics.Debug.WriteLine(msg);
                    }
                }

                vm.Series = items;

                _apiCache.Set(allSeriesCacheKey, items, new MemoryCacheEntryOptions
                {
                    Size = 1,
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10)
                });
            }
            catch (HttpRequestException ex)
            {
                Console.WriteLine($"[ALL SERIES ERROR] {ex.Message}");
                vm.ErrorMessage = "Unable to reach PEMS server.";
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                vm.ErrorMessage = "PEMS server timed out while loading series.";
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return new EmptyResult();
            }

            return View("~/Pages/AllSeries.cshtml", vm);
        }

        // Returns ONLY the Series Overview image (TitlesInSeriesImageUrl) for a series card
        // URL: /Marketing/GetSeriesOverviewImage?bcNo=SER%2F2627%2F0366&w=480
        [HttpGet("/Marketing/GetSeriesOverviewImage")]
        [AllowAnonymous]
        [ResponseCache(Duration = 86400, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> GetSeriesOverviewImage([FromQuery] string bcNo, [FromQuery] int? w, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(bcNo))
                return NotFound();

            var bypassCache = Request.Query["refresh"] == "1";
            var overviewCacheKey = $"overview:{bcNo.Trim().ToUpperInvariant()}";
            var client = _httpClientFactory.CreateClient("PemsClient");

            if (!bypassCache && _apiCache.TryGetValue(overviewCacheKey, out string? cachedProxyUrl) && !string.IsNullOrWhiteSpace(cachedProxyUrl))
                return await ServeOverviewProxyAsync(client, cachedProxyUrl, w, ct);

            var url = $"/api/public/series-marketing?bcNo={Uri.EscapeDataString(bcNo.Trim())}";

            try
            {
                using var response = await client.GetAsync(url, ct);
                if (!response.IsSuccessStatusCode)
                    return NotFound();

                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                var vm = await JsonSerializer.DeserializeAsync<SeriesMarketingViewModel>(stream, _jsonOptions, ct);

                if (vm == null || string.IsNullOrWhiteSpace(vm.TitlesInSeriesImageUrl))
                    return NotFound();

                var proxyUrl = ToProxyUrl(vm.TitlesInSeriesImageUrl, client.BaseAddress);
                if (string.IsNullOrWhiteSpace(proxyUrl))
                    return NotFound();

                _apiCache.Set(overviewCacheKey, proxyUrl, new MemoryCacheEntryOptions
                {
                    Size = 1,
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30)
                });

                return await ServeOverviewProxyAsync(client, proxyUrl, w, ct);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SERIES OVERVIEW IMG ERROR] bcNo={bcNo}: {ex.Message}");
                return NotFound();
            }
        }

        private async Task<IActionResult> ServeOverviewProxyAsync(HttpClient client, string proxyUrl, int? w, CancellationToken ct)
        {
            // External HTTPS image (e.g., Shopify CDN) — redirect directly
            if (proxyUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                proxyUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return Redirect(proxyUrl);
            }

            // Unwrap /Marketing/ProxyMedia?path=... to get the raw PEMS path
            const string proxyMediaPrefix = "/Marketing/ProxyMedia?path=";
            var upstreamUrl = proxyUrl.StartsWith(proxyMediaPrefix, StringComparison.OrdinalIgnoreCase)
                ? Uri.UnescapeDataString(proxyUrl[proxyMediaPrefix.Length..])
                : proxyUrl;

            // Pass ?w=... to PEMS GetAssetFile for smaller thumbnails
            if (w.HasValue && w.Value > 0 &&
                upstreamUrl.StartsWith("/Marketing/GetAssetFile", StringComparison.OrdinalIgnoreCase) &&
                !upstreamUrl.Contains("w=", StringComparison.OrdinalIgnoreCase))
            {
                upstreamUrl += (upstreamUrl.Contains('?') ? "&" : "?") + $"w={w.Value}";
            }

            // Serve directly through _mediaCache (no extra 302 redirect round trip)
            return await ProxyStreamAsync(client, upstreamUrl, ct);
        }
    }
}