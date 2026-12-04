using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace WorkOrderService.Api.Tests;

[Collection(WorkOrderApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class WorkOrderAuthorizationTests(WorkOrderApiFixture api)
{
    private static readonly Guid SomeWorkOrderId = Guid.Parse("00000000-0000-0000-0000-000000000001");

    public static TheoryData<string, string> Endpoints => new()
    {
        { "POST", "/api/work-orders" },
        { "PUT", $"/api/work-orders/{SomeWorkOrderId}/price" },
        { "POST", $"/api/work-orders/{SomeWorkOrderId}/payments" },
        { "POST", $"/api/work-orders/{SomeWorkOrderId}/assignments" }
    };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task WithoutAToken_IsUnauthorized(string method, string route)
    {
        using var response = await SendAsync(method, route, token: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task AsTailor_IsForbidden(string method, string route)
    {
        using var response = await SendAsync(method, route, api.CreateToken("Tailor"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task AsReceptionist_PassesAuthorization(string method, string route)
    {
        using var response = await SendAsync(method, route, api.CreateToken("Receptionist"));

        AssertPassedAuthorization(response);
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task AsAdmin_PassesAuthorization(string method, string route)
    {
        using var response = await SendAsync(method, route, api.CreateToken("Admin"));

        AssertPassedAuthorization(response);
    }

    private async Task<HttpResponseMessage> SendAsync(string method, string route, string? token)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), route)
        {
            Content = JsonContent.Create(new { })
        };
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await api.Client.SendAsync(request);
    }

    private static void AssertPassedAuthorization(HttpResponseMessage response)
    {
        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True((int)response.StatusCode < 500, $"The server failed with {(int)response.StatusCode}.");
    }
}
