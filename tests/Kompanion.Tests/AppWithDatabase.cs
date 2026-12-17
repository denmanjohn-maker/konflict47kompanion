using System.Net.Http.Json;
using Kompanion.Core.Contracts;
using Kompanion.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace Kompanion.Tests;

/// <summary>The whole app on its own Postgres.</summary>
public abstract class AppWithDatabase : IAsyncLifetime
{
    protected const string OwnerCode = "the-owner-code";
    protected const string Password = "correct horse";

    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18").Build();
    protected WebApplicationFactory<Program> App { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await postgres.StartAsync();
        var db = new Npgsql.NpgsqlConnectionStringBuilder(postgres.GetConnectionString());
        App = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
            .UseSetting("DATABASE_URL", $"postgresql://{db.Username}:{db.Password}@{db.Host}:{db.Port}/{db.Database}")
            .UseSetting("OWNER_CODE", OwnerCode)
            .ConfigureTestServices(services => services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero)));
    }

    public async Task DisposeAsync()
    {
        await App.DisposeAsync();
        await postgres.DisposeAsync();
    }

    protected static Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email, string code, string password = Password) =>
        client.PostAsJsonAsync("/api/account/register", new RegisterRequest(email, password, code));

    protected async Task<HttpClient> OwnerAsync()
    {
        var client = App.CreateClient();
        (await RegisterAsync(client, "owner@example.com", OwnerCode)).EnsureSuccessStatusCode();
        return client;
    }

    protected static async Task<CreatedInviteResponse> InviteAsync(HttpClient owner)
    {
        var response = await owner.PostAsJsonAsync("/api/invites", new CreateInviteRequest("Sam"));
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<CreatedInviteResponse>())!;
    }

    protected async Task InDatabaseAsync(Func<KompanionDbContext, Task> action)
    {
        await using var scope = App.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<KompanionDbContext>());
    }

    protected async Task<HttpClient> SignInOwnerAsync()
    {
        var client = App.CreateClient();
        (await client.PostAsJsonAsync("/api/account/sign-in", new SignInRequest("owner@example.com", Password))).EnsureSuccessStatusCode();
        return client;
    }

    protected async Task<HttpClient> PlayerAsync(HttpClient owner, string email)
    {
        var client = App.CreateClient();
        (await RegisterAsync(client, email, (await InviteAsync(owner)).Code)).EnsureSuccessStatusCode();
        return client;
    }
}
