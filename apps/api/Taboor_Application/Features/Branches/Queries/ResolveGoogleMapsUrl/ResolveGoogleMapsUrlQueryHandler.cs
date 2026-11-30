using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using MediatR;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Branches.DTOs;

namespace Taboor_Application.Features.Branches.Queries.ResolveGoogleMapsUrl;

public partial class ResolveGoogleMapsUrlQueryHandler(
    ITenantContext tenantContext) : IRequestHandler<ResolveGoogleMapsUrlQuery, ResolvedMapLocationDto>
{
    private const int MaxRedirects = 5;

    private static readonly HashSet<string> AllowedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "maps.app.goo.gl",
        "goo.gl",
        "google.com",
        "www.google.com",
        "maps.google.com"
    };

    private static readonly HttpClient RedirectClient = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(2)
    })
    {
        Timeout = TimeSpan.FromSeconds(6)
    };

    public async Task<ResolvedMapLocationDto> Handle(ResolveGoogleMapsUrlQuery request, CancellationToken ct)
    {
        await tenantContext.GetRequiredTenantForReadAsync(ct);

        if (string.IsNullOrWhiteSpace(request.Url)
            || !Uri.TryCreate(request.Url.Trim(), UriKind.Absolute, out var currentUri)
            || !IsAllowedGoogleMapsUri(currentUri))
        {
            throw AppException.Validation("Url", "Please provide a valid Google Maps URL.");
        }

        var resolvedUrl = currentUri.ToString();

        if (!TryExtractCoordinates(resolvedUrl, out var latitude, out var longitude))
        {
            resolvedUrl = await FollowGoogleMapsRedirectsAsync(currentUri, ct);

            if (!TryExtractCoordinates(resolvedUrl, out latitude, out longitude))
            {
                throw AppException.Validation("Url", "Could not extract coordinates from this Google Maps URL.");
            }
        }

        if (latitude is < -90 or > 90 || longitude is < -180 or > 180)
        {
            throw AppException.Validation("Url", "Could not extract coordinates from this Google Maps URL.");
        }

        var placeName = ExtractPlaceName(resolvedUrl);

        return new ResolvedMapLocationDto(latitude, longitude, resolvedUrl, placeName);
    }

    private static async Task<string> FollowGoogleMapsRedirectsAsync(Uri startUri, CancellationToken ct)
    {
        var currentUri = startUri;

        for (var hop = 0; hop < MaxRedirects; hop++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, currentUri);
            req.Headers.UserAgent.ParseAdd("Taboor-Dashboard/1.0");

            using var res = await RedirectClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

            if (!IsRedirectStatus(res.StatusCode) || res.Headers.Location is null)
            {
                return res.RequestMessage?.RequestUri?.ToString() ?? currentUri.ToString();
            }

            var nextUri = res.Headers.Location.IsAbsoluteUri
                ? res.Headers.Location
                : new Uri(currentUri, res.Headers.Location);

            if (!IsAllowedGoogleMapsUri(nextUri))
            {
                throw AppException.Validation("Url", "Please provide a valid Google Maps URL.");
            }

            currentUri = nextUri;

            if (TryExtractCoordinates(currentUri.ToString(), out _, out _))
            {
                return currentUri.ToString();
            }
        }

        return currentUri.ToString();
    }

    private static bool IsRedirectStatus(HttpStatusCode statusCode) => statusCode is
        HttpStatusCode.MovedPermanently or
        HttpStatusCode.Found or
        HttpStatusCode.SeeOther or
        HttpStatusCode.TemporaryRedirect or
        HttpStatusCode.PermanentRedirect;

    private static bool IsAllowedGoogleMapsUri(Uri uri)
    {
        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
        {
            return false;
        }

        var host = uri.Host;
        return AllowedHosts.Contains(host)
               || host.EndsWith(".google.com", StringComparison.OrdinalIgnoreCase)
               || host.EndsWith(".google.com.eg", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryExtractCoordinates(string url, out double latitude, out double longitude)
    {
        foreach (var regex in new[] { ExactPinRegex(), AtCoordsRegex(), QueryCoordsRegex() })
        {
            var match = regex.Match(url);
            if (match.Success
                && double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out latitude)
                && double.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out longitude))
            {
                return true;
            }
        }

        latitude = 0;
        longitude = 0;
        return false;
    }

    private static string? ExtractPlaceName(string url)
    {
        var match = PlaceNameRegex().Match(url);
        if (!match.Success)
        {
            return null;
        }

        var raw = match.Groups[1].Value.Replace('+', ' ');
        var decoded = Uri.UnescapeDataString(raw).Trim();
        return string.IsNullOrWhiteSpace(decoded) ? null : decoded;
    }

    [GeneratedRegex(@"!3d(-?\d+\.\d+)!4d(-?\d+\.\d+)")]
    private static partial Regex ExactPinRegex();

    [GeneratedRegex(@"@(-?\d+\.\d+),(-?\d+\.\d+)")]
    private static partial Regex AtCoordsRegex();

    [GeneratedRegex(@"[?&](?:q|ll|query)=(-?\d+\.\d+)(?:,|%2C)(-?\d+\.\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex QueryCoordsRegex();

    [GeneratedRegex(@"/maps/place/([^/]+)/", RegexOptions.IgnoreCase)]
    private static partial Regex PlaceNameRegex();
}
