using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using SwiftRide.Contracts.Common;

namespace TripService.Application.Services;

public interface ITripPaymentSourceClient
{
    Task<bool> ExistsAsync(Guid tokenId, string provider, CancellationToken ct);
}

public sealed class TripPaymentSourceClient(HttpClient httpClient, IHttpContextAccessor httpContext) : ITripPaymentSourceClient
{
    public async Task<bool> ExistsAsync(Guid tokenId, string provider, CancellationToken ct)
    {
        var authorization = httpContext.HttpContext?.Request.Headers.Authorization.ToString();
        if (!AuthenticationHeaderValue.TryParse(authorization, out var bearer) ||
            !string.Equals(bearer.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase))
            throw new HttpRequestException("A Rider bearer token is required.", null, HttpStatusCode.Unauthorized);

        using var request = new HttpRequestMessage(HttpMethod.Get, "api/payment-tokens");
        request.Headers.Authorization = bearer;
        using var response = await httpClient.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<ApiResponse<PaymentSource[]>>(ct);
        var sources = result?.Data ?? throw new JsonException("The payment source list is missing.");
        return sources.Any(source => source.Id == tokenId && source.Provider == provider);
    }

    private sealed record PaymentSource(Guid Id, string Provider);
}
