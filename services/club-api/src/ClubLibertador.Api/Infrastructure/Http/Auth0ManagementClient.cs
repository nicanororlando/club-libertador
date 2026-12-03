using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using Microsoft.Extensions.Options;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace ClubLibertador.Api.Infrastructure.Http;

/// <summary>The Auth0 Management API operations club-api needs; failures become 503 <c>identity_unavailable</c>.</summary>
public interface IAuth0ManagementClient
{
    /// <summary>Asks Auth0 to resend the verification email; <c>false</c> when Auth0 has no such user.</summary>
    Task<bool> SendVerificationEmailAsync(string authSubject, CancellationToken cancellationToken);

    /// <summary>Sets <c>app_metadata.admin</c> (the post-login Action then requires MFA); <c>false</c> when Auth0 has no such user.</summary>
    Task<bool> SetAdminAsync(string authSubject, bool isAdmin, CancellationToken cancellationToken);

    /// <summary>Deletes the Auth0 user; <c>false</c> when Auth0 has no such user.</summary>
    Task<bool> DeleteUserAsync(string authSubject, CancellationToken cancellationToken);
}

public sealed class Auth0ManagementOptions
{
    /// <summary>
    /// <c>Auth0:ManagementDomain</c> / <c>AUTH0_MGMT_DOMAIN</c>: the tenant's canonical domain (for example
    /// <c>clublibertador-n2a.us.auth0.com</c>), base address and audience of the Management API; <c>Auth0:Domain</c> may be a
    /// custom domain and stays the token issuer.
    /// </summary>
    [Required]
    [RegularExpression("^[A-Za-z0-9.-]+$")]
    public string ManagementDomain { get; set; } = string.Empty;

    /// <summary><c>AUTH0_MGMT_CLIENT_ID</c>: the <c>club-api-management</c> M2M application.</summary>
    [Required]
    public string ClientId { get; set; } = string.Empty;

    /// <summary><c>AUTH0_MGMT_CLIENT_SECRET</c> (secret store only).</summary>
    [Required]
    public string ClientSecret { get; set; } = string.Empty;
}

public static class Auth0ManagementRegistration
{
    public const string ErrorCode = "identity_unavailable";

    public static IServiceCollection AddClubAuth0Management(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<Auth0ManagementOptions>()
            .Configure(o =>
            {
                o.ManagementDomain = ConfigurationAliases.Get(configuration, "Auth0:ManagementDomain", "AUTH0_MGMT_DOMAIN") ?? string.Empty;
                o.ClientId = ConfigurationAliases.Get(configuration, "Auth0Management:ClientId", "AUTH0_MGMT_CLIENT_ID") ?? string.Empty;
                o.ClientSecret =
                    ConfigurationAliases.Get(configuration, "Auth0Management:ClientSecret", "AUTH0_MGMT_CLIENT_SECRET") ?? string.Empty;
            })
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<Auth0ManagementTokenCache>();
        services.AddHttpClient<IAuth0ManagementClient, Auth0ManagementClient>((provider, http) =>
                http.BaseAddress = new Uri($"https://{provider.GetRequiredService<IOptions<Auth0ManagementOptions>>().Value.ManagementDomain}/"))
            .AddClubDefaults();
        return services;
    }
}

/// <summary>The client-credentials token, shared by every typed-client instance until shortly before it expires.</summary>
internal sealed class Auth0ManagementTokenCache(TimeProvider timeProvider) : IDisposable
{
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(1);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _expiresAt;

    public async Task<string> GetAsync(Func<CancellationToken, Task<(string Token, TimeSpan Lifetime)>> fetch, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_token is null || timeProvider.GetUtcNow() >= _expiresAt)
            {
                var (token, lifetime) = await fetch(cancellationToken);
                _token = token;
                _expiresAt = timeProvider.GetUtcNow() + lifetime - RefreshMargin;
            }

            return _token;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Invalidate() => _token = null;

    public void Dispose() => _gate.Dispose();
}

internal sealed partial class Auth0ManagementClient(
    HttpClient http,
    Auth0ManagementTokenCache tokens,
    IOptions<Auth0ManagementOptions> options,
    ILogger<Auth0ManagementClient> logger) : IAuth0ManagementClient
{
    public Task<bool> SendVerificationEmailAsync(string authSubject, CancellationToken cancellationToken) =>
        SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, "api/v2/jobs/verification-email")
            {
                Content = JsonContent.Create(new { user_id = authSubject }),
            },
            cancellationToken);

    public Task<bool> SetAdminAsync(string authSubject, bool isAdmin, CancellationToken cancellationToken) =>
        SendAsync(
            () => new HttpRequestMessage(HttpMethod.Patch, UserPath(authSubject))
            {
                Content = JsonContent.Create(new { app_metadata = new { admin = isAdmin } }),
            },
            cancellationToken);

    public Task<bool> DeleteUserAsync(string authSubject, CancellationToken cancellationToken) =>
        SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, UserPath(authSubject)), cancellationToken);

    private static string UserPath(string authSubject)
    {
        ArgumentException.ThrowIfNullOrEmpty(authSubject);
        return $"api/v2/users/{Uri.EscapeDataString(authSubject)}";
    }

    private async Task<bool> SendAsync(Func<HttpRequestMessage> createRequest, CancellationToken cancellationToken)
    {
        try
        {
            var token = await tokens.GetAsync(FetchTokenAsync, cancellationToken);
            using var request = createRequest();
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return false;
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                tokens.Invalidate();
            }

            throw Unavailable((int)response.StatusCode);
        }
        catch (Exception exception) when (IsTransportFailure(exception, cancellationToken))
        {
            LogTransportFailure(logger, exception);
            throw new DependencyUnavailableException(Auth0ManagementRegistration.ErrorCode, "The identity provider is unavailable. Try again later.");
        }
    }

    private async Task<(string Token, TimeSpan Lifetime)> FetchTokenAsync(CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync(
            "oauth/token",
            new
            {
                grant_type = "client_credentials",
                client_id = options.Value.ClientId,
                client_secret = options.Value.ClientSecret,
                audience = $"https://{options.Value.ManagementDomain}/api/v2/",
            },
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw Unavailable((int)response.StatusCode);
        }

        TokenResponse? body;
        try
        {
            body = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken);
        }
        catch (JsonException)
        {
            body = null;
        }

        if (string.IsNullOrEmpty(body?.AccessToken) || body.ExpiresIn <= 0)
        {
            LogMalformedToken(logger);
            throw new DependencyUnavailableException(Auth0ManagementRegistration.ErrorCode, "The identity provider is unavailable. Try again later.");
        }

        return (body.AccessToken, TimeSpan.FromSeconds(body.ExpiresIn));
    }

    private DependencyUnavailableException Unavailable(int status)
    {
        LogFailedStatus(logger, status);
        return new DependencyUnavailableException(Auth0ManagementRegistration.ErrorCode, "The identity provider is unavailable. Try again later.");
    }

    private static bool IsTransportFailure(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or TimeoutRejectedException or BrokenCircuitException
        || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Auth0 Management API answered {Status}")]
    private static partial void LogFailedStatus(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Auth0 Management API unreachable or timed out")]
    private static partial void LogTransportFailure(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Auth0 token endpoint returned a malformed body")]
    private static partial void LogMalformedToken(ILogger logger);

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}
