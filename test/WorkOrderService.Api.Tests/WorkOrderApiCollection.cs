namespace WorkOrderService.Api.Tests;

[CollectionDefinition(Name)]
public class WorkOrderApiCollection : IClassFixture<WorkOrderApiFixture>
{
    public const string Name = "work-order-api";
}
