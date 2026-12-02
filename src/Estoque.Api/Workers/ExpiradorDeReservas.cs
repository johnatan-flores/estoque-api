using Estoque.Application.Reservas;

namespace Estoque.Api.Workers;

/// <summary>Expira reservas vencidas periodicamente, devolvendo a quantidade ao saldo disponível.</summary>
internal sealed partial class ExpiradorDeReservas(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<ExpiradorDeReservas> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalo = TimeSpan.FromSeconds(configuration.GetValue("Reservas:IntervaloExpiracaoSegundos", 60));
        using var timer = new PeriodicTimer(intervalo);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var expiradas = await scope.ServiceProvider.GetRequiredService<ReservaService>().ExpirarVencidasAsync(lote: 200, stoppingToken);
                if (expiradas > 0) LogExpiradas(logger, expiradas);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFalha(logger, ex); // não derruba o worker; tenta no próximo ciclo
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Quantidade} reserva(s) expirada(s)")]
    private static partial void LogExpiradas(ILogger logger, int quantidade);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha ao expirar reservas")]
    private static partial void LogFalha(ILogger logger, Exception ex);
}
