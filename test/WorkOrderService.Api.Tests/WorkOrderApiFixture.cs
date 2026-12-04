using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Testcontainers.PostgreSql;
using WorkOrderService.Application.WorkOrders.CreateWorkOrder;
using WorkOrderService.Infrastructure.Persistence;
using WorkOrderService.Infrastructure.Persistence.Entities;

namespace WorkOrderService.Api.Tests;

public sealed class WorkOrderApiFixture : IAsyncLifetime
{
    private const string Issuer = "sastreria-identity";
    private const string Audience = "sastreria-api";

    private static readonly RSA SigningRsa = RSA.Create(2048);
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:10").Build();
    private readonly Dictionary<string, string?> _originalEnvironment = [];
    private WebApplicationFactory<Program> _factory = null!;

    public HttpClient Client { get; private set; } = null!;
    public IServiceProvider Services => _factory.Services;
    public Guid WorkOrderId { get; private set; }
    public Guid TailorId { get; private set; }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        SetEnvironment("ConnectionStrings__WorkOrderDb", _postgres.GetConnectionString());
        SetEnvironment("RABBITMQ_USER", "api-test");
        SetEnvironment("RABBITMQ_PASSWORD", "api-test-password");
        SetEnvironment("Jwt__PublicKeyPem", SigningRsa.ExportSubjectPublicKeyInfoPem());
        SetEnvironment("Jwt__Issuer", Issuer);
        SetEnvironment("Jwt__Audience", Audience);

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(Environments.Development);
            builder.ConfigureTestServices(services => services.RemoveAll<IHostedService>());
        });
        Client = _factory.CreateClient();

        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<WorkOrderDbContext>();
        await dbContext.Database.MigrateAsync();

        var created = await scope.ServiceProvider.GetRequiredService<CreateWorkOrderHandler>()
            .HandleAsync(new CreateWorkOrderCommand(
                "API Test Customer",
                "3001234567",
                "Trouser",
                [new CreateWorkOrderJob("Hem", 1)]));
        WorkOrderId = created.Id.Value;
        TailorId = Guid.NewGuid();
        dbContext.AssignableTailors.Add(AssignableTailorProjection.Create(TailorId, true, DateTimeOffset.UtcNow));
        await dbContext.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
        foreach (var (Key, value) in _originalEnvironment)
            Environment.SetEnvironmentVariable(Key, value);
    }

    public string CreateToken(string role) => WriteToken(
        role, new SigningCredentials(new RsaSecurityKey(SigningRsa), SecurityAlgorithms.RsaSha256));

    public string CreateHmacToken(string role) => WriteToken(
        role,
        new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes("not-the-rsa-key-but-a-long-test-secret")),
            SecurityAlgorithms.HmacSha256));

    private static string WriteToken(string role, SigningCredentials credentials)
    {
        var token = new JwtSecurityToken(
            Issuer,
            Audience,
            [new Claim("sub", Guid.NewGuid().ToString()), new Claim("role", role)],
            DateTime.UtcNow.AddSeconds(-1),
            DateTime.UtcNow.AddMinutes(5),
            credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private void SetEnvironment(string key, string value)
    {
        _originalEnvironment[key] = Environment.GetEnvironmentVariable(key);
        Environment.SetEnvironmentVariable(key, value);
    }
}
