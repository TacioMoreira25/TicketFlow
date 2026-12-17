using FluentValidation;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog;
using StackExchange.Redis;
using System.Text.Json;
using TicketFlow.Api.BackgroundServices;
using TicketFlow.Api.Middlewares;
using TicketFlow.Application.Interfaces;
using TicketFlow.Application.Validators;
using TicketFlow.Infrastructure.Data;
using TicketFlow.Infrastructure.Services;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

var seqUrl = builder.Configuration["Seq:Url"] ?? "http://localhost:5341";

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console() 
    .WriteTo.Seq(seqUrl)
    .CreateLogger();

builder.Host.UseSerilog();
builder.Services.AddControllers();
builder.Services.AddValidatorsFromAssemblyContaining<CreateEventValidator>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddSingleton<IConnectionMultiplexer>(sp =>
{
    var redisConnectionString = builder.Configuration.GetConnectionString("redis-cache") ?? "";

    if (string.IsNullOrEmpty(redisConnectionString))
    {
        redisConnectionString = "localhost";
    }

    var configuration = ConfigurationOptions.Parse(redisConnectionString, true);
    
    configuration.AbortOnConnectFail = false;
    
    return ConnectionMultiplexer.Connect(configuration);
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

var connectionString = builder.Configuration.GetConnectionString("ticketflow-db");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseMySql(connectionString,new MySqlServerVersion(new Version(8, 0, 30))));

builder.Services.AddScoped<IEventService, EventService>();
builder.Services.AddScoped<IMessageBusService, RabbitMqService>();
builder.Services.AddHostedService<EmailWorker>();

builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy("API operacional"))
    .AddAsyncCheck("mysql", async ct =>
    {
        using var scope = builder.Services.BuildServiceProvider().CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Database.CanConnectAsync(ct)
            ? HealthCheckResult.Healthy("MySQL conectado")
            : HealthCheckResult.Unhealthy("MySQL inacessível");
    })
    .AddAsyncCheck("redis", async ct =>
    {
        try
        {
            using var scope = builder.Services.BuildServiceProvider().CreateScope();
            var redis = scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>();
            await redis.GetDatabase().PingAsync();
            return HealthCheckResult.Healthy("Redis conectado");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Degraded($"Redis indisponível: {ex.Message}");
        }
    });

var app = builder.Build();

app.UseSerilogRequestLogging();

app.UseMiddleware<GlobalExceptionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AllowAll");
app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json";
        var payload = new
        {
            status = report.Status.ToString(),
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
            checks = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                durationMs = Math.Round(e.Value.Duration.TotalMilliseconds, 2),
                description = e.Value.Description
            })
        };
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
});

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var context = services.GetRequiredService<AppDbContext>();
        
        context.Database.Migrate();
        
        Log.Information("Banco de dados migrado com sucesso!");
    }
    catch (Exception ex)
    {
        Log.Error(ex, "Ocorreu um erro ao migrar o banco de dados.");
    }
}

app.Run();

public partial class Program {}
