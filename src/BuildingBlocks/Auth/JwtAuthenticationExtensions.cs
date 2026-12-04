using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace Auth;

public static class JwtAuthenticationExtensions
{
    public static IServiceCollection AddJwtPublicKeyAuthentication(
       this IServiceCollection services,
       IConfiguration configuration)
    {
        var publicKeyPath = configuration["Jwt:PublicKeyPath"];
        var publicKeyPem = configuration["Jwt:PublicKeyPem"]
            ?? (string.IsNullOrWhiteSpace(publicKeyPath) ? null : File.ReadAllText(publicKeyPath));
        if (string.IsNullOrWhiteSpace(publicKeyPem))
            throw new InvalidOperationException("Configure Jwt:PublicKeyPath (or Jwt:PublicKeyPem) for token validation.");
        if (publicKeyPem.Contains("PRIVATE KEY", StringComparison.Ordinal))
            throw new InvalidOperationException("A service must receive only the JWT public key, never the private key.");

        var rsa = RSA.Create();
        try
        {
            rsa.ImportFromPem(publicKeyPem);
            if (rsa.KeySize < 2048)
            {
                rsa.Dispose();
                throw new InvalidOperationException("Jwt:PublicKeyPem must contain an RSA public key of at least 2048 bits.");
            }
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException)
        {
            rsa.Dispose();
            throw new InvalidOperationException("Jwt:PublicKeyPem must contain a valid RSA public key of at least 2048 bits.", exception);
        }

        var keyId = Convert.ToHexString(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()))[..16];
        var signingKey = new RsaSecurityKey(rsa) { KeyId = keyId };
        services.AddSingleton<SecurityKey>(signingKey);
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = configuration["Jwt:Issuer"] ?? "sastreria-identity",
                    ValidateAudience = true,
                    ValidAudience = configuration["Jwt:Audience"] ?? "sastreria-api",
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = signingKey,
                    RoleClaimType = "role",
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256]
                };
            });

        services.AddAuthorization(options =>
        {
            options.AddPolicy(Policies.AdminOnly, policy => policy.RequireRole(Roles.Admin));
            options.AddPolicy(
                Policies.WorkOrderOperators,
                policy => policy.RequireRole(Roles.Admin, Roles.Receptionist));
        });

        return services;
    }
}
