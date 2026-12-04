using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using WorkOrderService.Api.WorkOrders;
using WorkOrderService.Domain.Repositories;
using WorkOrderService.Domain.ValueObjects;

namespace WorkOrderService.Api.Tests;

[Collection(WorkOrderApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class AssignTailorEndpointTests(WorkOrderApiFixture api)
{
    [Fact]
    public async Task AssignTailor_RequiresWorkOrderOperatorAndPersistsAssignment()
    {
        var route = $"/api/work-orders/{api.WorkOrderId}/assignments";
        var body = new { tailorId = api.TailorId };

        using var anonymousResponse = await SendAsync(route, body, token: null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);

        using var tailorResponse = await SendAsync(route, body, api.CreateToken("Tailor"));
        Assert.Equal(HttpStatusCode.Forbidden, tailorResponse.StatusCode);

        using var symmetricResponse = await SendAsync(route, body, api.CreateHmacToken("Admin"));
        Assert.Equal(HttpStatusCode.Unauthorized, symmetricResponse.StatusCode);

        using var adminResponse = await SendAsync(route, body, api.CreateToken("Admin"));
        Assert.Equal(HttpStatusCode.OK, adminResponse.StatusCode);
        var result = await adminResponse.Content.ReadFromJsonAsync<AssignTailorResponse>();
        Assert.NotNull(result);
        Assert.Equal(api.WorkOrderId, result.WorkOrderId);
        Assert.Equal(api.TailorId, result.TailorId);

        await using var verificationScope = api.Services.CreateAsyncScope();
        var repository = verificationScope.ServiceProvider.GetRequiredService<IWorkOrderRepository>();
        var workOrder = await repository.GetByIdAsync(new WorkOrderId(api.WorkOrderId));
        Assert.NotNull(workOrder);
        Assert.Equal(new TailorId(api.TailorId), workOrder.TailorId);
    }

    private async Task<HttpResponseMessage> SendAsync(string route, object body, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, route) { Content = JsonContent.Create(body) };
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await api.Client.SendAsync(request);
    }
}
