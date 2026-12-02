using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Estoque.Api.Infra;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.MsSql;

namespace Estoque.IntegrationTests.Infra;

/// <summary>
/// Sobe a API real contra um SQL Server real em container (Testcontainers).
/// Concorrência, índices únicos e RowVersion só são testados de verdade num banco de verdade.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
    private readonly string _chaveJwt = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    public RelogioDeTeste Relogio { get; } = new();

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public async Task InitializeAsync() => await _sql.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _sql.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Estoque", _sql.GetConnectionString());
        builder.UseSetting("Jwt:Chave", _chaveJwt);
        builder.UseSetting("Database:AplicarMigracoes", "true");
        builder.UseSetting("Reservas:ExpiracaoAutomatica", "false");
        builder.ConfigureTestServices(s =>
        {
            s.RemoveAll<TimeProvider>();
            s.AddSingleton<TimeProvider>(Relogio);
        });
    }

    public HttpClient ClienteComo(string perfil, string usuario = "teste")
    {
        var cliente = CreateClient();
        var opcoes = Services.GetRequiredService<OpcoesJwt>();
        var token = SegurancaExtensions.EmitirToken(opcoes, usuario, perfil, TimeProvider.System);
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return cliente;
    }
}

[CollectionDefinition(Nome)]
public sealed class ColecaoApi : ICollectionFixture<ApiFactory>
{
    public const string Nome = "api";
}

/// <summary>Relógio controlável para testar expiração sem esperar o tempo passar.</summary>
public sealed class RelogioDeTeste : TimeProvider
{
    private TimeSpan _avanco;
    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + _avanco;
    public void Avancar(TimeSpan tempo) => _avanco += tempo;
}

public static class HttpExtensions
{
    public static async Task<T> LerAsync<T>(this HttpResponseMessage resposta)
    {
        if (!resposta.IsSuccessStatusCode)
            throw new HttpRequestException($"{(int)resposta.StatusCode}: {await resposta.Content.ReadAsStringAsync()}");
        return (await resposta.Content.ReadFromJsonAsync<T>(ApiFactory.Json))!;
    }

    public static async Task<string?> CodigoDoProblemaAsync(this HttpResponseMessage resposta)
    {
        using var doc = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("codigo", out var codigo) ? codigo.GetString() : null;
    }
}
