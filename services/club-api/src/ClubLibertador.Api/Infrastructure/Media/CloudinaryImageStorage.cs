using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace ClubLibertador.Api.Infrastructure.Media;

/// <summary>
/// Cloudinary (spec 14) through a named client with the standard resilience handler: signed upload tickets for the browser
/// (<c>public_id</c>, <c>timestamp</c>, <c>allowed_formats</c> and <c>overwrite=false</c> signed with the API secret, so a ticket can't
/// replace an image after it was confirmed), the Admin API to read an uploaded image, and signed destroy and server uploads. Every failure,
/// timeout or malformed body becomes 503 <c>image_storage_unavailable</c>.
/// </summary>
internal sealed partial class CloudinaryImageStorage : IImageStorage
{
    public const string HttpClientName = "cloudinary";
    public const string ApiBase = "https://api.cloudinary.com/v1_1/";
    public const string DeliveryBase = "https://res.cloudinary.com/";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CloudinaryImageStorage> _logger;
    private readonly CloudinaryAccount _account;

    public CloudinaryImageStorage(
        IHttpClientFactory httpClientFactory, IOptions<MediaOptions> options, TimeProvider timeProvider, ILogger<CloudinaryImageStorage> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _httpClientFactory = httpClientFactory;
        _timeProvider = timeProvider;
        _logger = logger;
        Folder = options.Value.Folder;
        _account = CloudinaryAccount.ParseOrEmpty(options.Value.CloudinaryUrl);
    }

    public string Folder { get; }

    public UploadTicket CreateUploadTicket(string storageId, DateTimeOffset now)
    {
        var fields = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["allowed_formats"] = ImageRules.AllowedFormats,
            ["overwrite"] = "false",
            ["public_id"] = storageId,
            ["timestamp"] = Timestamp(now),
        };
        var signature = Sign(fields);
        fields["api_key"] = _account.ApiKey;
        fields["signature"] = signature;
        return new UploadTicket($"{ApiBase}{Uri.EscapeDataString(_account.CloudName)}/image/upload", fields, now + ImageRules.TicketLifetime);
    }

    public async Task<StoredImage?> FindAsync(string storageId, CancellationToken cancellationToken)
    {
        var resource = await SendAsync<ResourceBody>(
            () =>
            {
                var request = new HttpRequestMessage(HttpMethod.Get, $"resources/image/upload/{EscapePath(storageId)}");
                request.Headers.Authorization = new AuthenticationHeaderValue(
                    "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_account.ApiKey}:{_account.ApiSecret}")));
                return request;
            },
            cancellationToken);
        return resource is null ? null : ToImage(resource, storageId);
    }

    public async Task DeleteAsync(string storageId, CancellationToken cancellationToken) =>
        _ = await SendAsync<DestroyBody>(
            () => new HttpRequestMessage(HttpMethod.Post, "image/destroy")
            {
                Content = new FormUrlEncodedContent(Signed(new(StringComparer.Ordinal) { ["invalidate"] = "true", ["public_id"] = storageId })),
            },
            cancellationToken);

    public async Task<StoredImage> UploadAsync(string storageId, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        var uploaded = await SendAsync<ResourceBody>(
            () =>
            {
                var form = new MultipartFormDataContent();
                foreach (var (name, value) in Signed(new(StringComparer.Ordinal) { ["public_id"] = storageId }))
                {
                    form.Add(new StringContent(value), name);
                }

                form.Add(new ByteArrayContent(content.ToArray()), "file", "image");
                return new HttpRequestMessage(HttpMethod.Post, "image/upload") { Content = form };
            },
            cancellationToken);
        return ToImage(uploaded ?? throw Malformed(), storageId);
    }

    public string DeliveryUrl(string storageId, int width) =>
        $"{DeliveryBase}{Uri.EscapeDataString(_account.CloudName)}/image/upload/f_auto,q_auto,w_{width.ToString(CultureInfo.InvariantCulture)}/{EscapePath(storageId)}";

    /// <summary>Cloudinary's API signature: SHA-1 of the sorted <c>key=value</c> pairs joined by <c>&amp;</c>, followed by the API secret.</summary>
    [SuppressMessage("Security", "CA5350", Justification = "Cloudinary's request signature protocol is SHA-1; it authenticates requests, it doesn't protect data.")]
    internal string Sign(IReadOnlyDictionary<string, string> parameters)
    {
        var payload = string.Join('&', parameters.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value}")) + _account.ApiSecret;
        return Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(payload)));
    }

    private SortedDictionary<string, string> Signed(SortedDictionary<string, string> parameters)
    {
        parameters["timestamp"] = Timestamp(_timeProvider.GetUtcNow());
        var signature = Sign(parameters);
        parameters["api_key"] = _account.ApiKey;
        parameters["signature"] = signature;
        return parameters;
    }

    private static string Timestamp(DateTimeOffset now) => now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    private static string EscapePath(string storageId) => string.Join('/', storageId.Split('/').Select(Uri.EscapeDataString));

    private StoredImage ToImage(ResourceBody body, string storageId) =>
        body.Format is { Length: > 0 } format && body.Bytes is { } bytes && body.Width is { } width && body.Height is { } height
            ? new StoredImage(body.PublicId ?? storageId, format == "jpeg" ? "jpg" : format, bytes, width, height)
            : throw Malformed();

    /// <summary>The parsed body of a 2xx answer, <c>null</c> for 404; anything else throws 503.</summary>
    private async Task<T?> SendAsync<T>(Func<HttpRequestMessage> createRequest, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            using var request = createRequest();
            using var http = _httpClientFactory.CreateClient(HttpClientName);
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                LogFailedStatus(_logger, (int)response.StatusCode);
                throw MediaErrorCodes.StorageUnavailable();
            }

            return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken) ?? throw Malformed();
        }
        catch (JsonException exception)
        {
            LogMalformed(_logger, exception);
            throw MediaErrorCodes.StorageUnavailable();
        }
        catch (Exception exception) when (exception is HttpRequestException or TimeoutRejectedException or BrokenCircuitException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogTransportFailure(_logger, exception);
            throw MediaErrorCodes.StorageUnavailable();
        }
    }

    private Common.DependencyUnavailableException Malformed()
    {
        LogMalformedBody(_logger);
        return MediaErrorCodes.StorageUnavailable();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cloudinary answered {Status}")]
    private static partial void LogFailedStatus(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cloudinary unreachable or timed out")]
    private static partial void LogTransportFailure(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cloudinary returned a body that isn't valid JSON")]
    private static partial void LogMalformed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cloudinary returned a body without the expected fields")]
    private static partial void LogMalformedBody(ILogger logger);

    private sealed record ResourceBody(string? PublicId, string? Format, long? Bytes, int? Width, int? Height);

    private sealed record DestroyBody([property: JsonPropertyName("result")] string? Result);
}
