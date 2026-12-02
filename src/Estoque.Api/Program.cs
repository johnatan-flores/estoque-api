using System.Text.Json.Serialization;
using Azure.Identity;
using Estoque.Api.Endpoints;
using Estoque.Api.Infra;
using Estoque.Api.Workers;
using Estoque.Application;
using Estoque.Infrastructure;
using Estoque.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Segredos em produção vêm do Azure Key Vault (ex.: segredos "ConnectionStrings--Estoque" e "Jwt--Chave").
if (builder.Configuration["KeyVault:Uri"] is { Length: > 0 } keyVaultUri)
    builder.Configuration.AddAzureKeyVault(new Uri(keyVaultUri), new DefaultAzureCredential());

builder.Host.UseSerilog((ctx, lc) => lc
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {CorrelationId} {Message:lj}{NewLine}{Exception}"));

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddSeguranca(builder.Configuration);

builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = c => c.ProblemDetails.Extensions["traceId"] = c.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<TratadorDeExcecoes>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("sqlserver");

if (builder.Configuration.GetValue("Reservas:ExpiracaoAutomatica", true))
    builder.Services.AddHostedService<ExpiradorDeReservas>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Estoque API", Version = "v1", Description = "Gestão de estoque multi-depósito" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Em desenvolvimento, gere um token em POST /api/auth/token-dev."
    });
    c.AddSecurityRequirement(doc => new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", doc)] = [] });
});

var app = builder.Build();

await PrepararBancoAsync(app);

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    app.MapAuthDev();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health").AllowAnonymous();
app.MapCadastros();
app.MapMovimentacoes();
app.MapSaldosEReservas();

await app.RunAsync();

static async Task PrepararBancoAsync(WebApplication app)
{
    await using var scope = app.Services.CreateAsyncScope();
    if (app.Configuration.GetValue<bool>("Database:AplicarMigracoes"))
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    if (app.Configuration.GetValue<bool>("Database:PopularDadosExemplo"))
        await scope.ServiceProvider.GetRequiredService<DadosDeExemplo>().AplicarAsync();
}

public partial class Program;
