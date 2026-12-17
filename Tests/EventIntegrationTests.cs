using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TicketFlow.Application.DTOs;
using TicketFlow.Infrastructure.Data;
using Xunit;
using TicketFlow.Domain.Entities;

namespace TicketFlow.Tests;

public class EventIntegrationTests : IClassFixture<IntegrationTestWebAppFactory>
{
    private readonly HttpClient _client;
    private readonly IntegrationTestWebAppFactory _factory;

    public EventIntegrationTests(IntegrationTestWebAppFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task CreateEvent_Should_SaveToDatabase()
    {
        // Arrange
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await context.Database.EnsureCreatedAsync();
        }

        var request = new CreateEventRequest("Rock in Rio Teste", DateTime.Now.AddDays(30), "Show épico");

        // Act
        var response = await _client.PostAsJsonAsync("/api/events", request);

        // Assert
        response.EnsureSuccessStatusCode();

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var eventoNoBanco = await context.Events.FirstOrDefaultAsync(e => e.Title == "Rock in Rio Teste");
            
            eventoNoBanco.Should().NotBeNull(); 
            eventoNoBanco!.Description.Should().Be("Show épico");
        }
    }
    
    [Fact]
    public async Task CreateEvent_WithInvalidData_ShouldReturnBadRequest()
    {
        // Arrange
        var request = new CreateEventRequest("", DateTime.Now.AddDays(10), "Descrição");

        // Act
        var response = await _client.PostAsJsonAsync("/api/events", request);

        // Assert
        response.StatusCode.Should().Be(System.Net.HttpStatusCode.BadRequest);
    }
    
    [Fact]
    public async Task BuyTicket_Should_ChangeStatusToSold()
    {
        // Arrange
        var ticketId = Guid.NewGuid();

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await context.Database.EnsureCreatedAsync();
            
            var evento = new Event("Show Final", DateTime.Now.AddDays(5), "Desc");
            context.Events.Add(evento);
            await context.SaveChangesAsync(); 

            var ticket = new Ticket(evento.Id, 100m); 
            context.Tickets.Add(ticket);
            await context.SaveChangesAsync();

            ticketId = ticket.Id;
        }

        var buyRequest = new BuyTicketRequest(ticketId, "Comprador Teste");

        // Act
        var response = await _client.PostAsJsonAsync("/api/events/buy", buyRequest);

        // Assert
        response.EnsureSuccessStatusCode();

        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var ticketNoBanco = await context.Tickets.FindAsync(ticketId);

            ticketNoBanco.Should().NotBeNull();
            ticketNoBanco!.Status.Should().Be(TicketStatus.Sold);
            ticketNoBanco.OwnerName.Should().Be("Comprador Teste");
        }
    }

    [Fact]
    public async Task HealthCheck_Should_ReturnOkWithStructuredJson()
    {
        var response = await _client.GetAsync("/health");

        response.EnsureSuccessStatusCode();
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/json");

        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("Healthy");
        body.Should().Contain("mysql");
    }
}