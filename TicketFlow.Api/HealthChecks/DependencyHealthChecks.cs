using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;
using TicketFlow.Infrastructure.Data;

namespace TicketFlow.Api.HealthChecks;

public class MySqlHealthCheck(AppDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy("MySQL conectado")
                : HealthCheckResult.Unhealthy("MySQL inacessível");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy($"Erro ao conectar no MySQL: {ex.Message}", ex);
        }
    }
}

public class RedisHealthCheck(IConnectionMultiplexer redis) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await redis.GetDatabase().PingAsync();
            return HealthCheckResult.Healthy("Redis conectado");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Degraded($"Redis indisponível: {ex.Message}");
        }
    }
}
