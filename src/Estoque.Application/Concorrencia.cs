using Estoque.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Application;

/// <summary>
/// Executa um caso de uso com concorrência otimista: se outra requisição alterou o mesmo saldo
/// (RowVersion) ou criou o mesmo registro único, descarta o estado e tenta de novo com o dado atualizado.
/// Na nova tentativa as regras são reavaliadas — é isso que impede vender duas vezes o mesmo saldo.
/// </summary>
internal static class Concorrencia
{
    private const int MaximoTentativas = 15;

    public static async Task<T> ExecutarAsync<T>(IAppDbContext db, Func<Task<T>> operacao, CancellationToken ct)
    {
        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                return await operacao();
            }
            catch (DbUpdateException ex) when (db.EhConflitoDeConcorrencia(ex))
            {
                db.DescartarAlteracoes();
                if (tentativa >= MaximoTentativas)
                    throw new ConflitoException("concorrencia_esgotada",
                        "O recurso está sendo alterado por outras requisições. Tente novamente.");
                // Backoff com jitter para não sincronizar as requisições concorrentes.
                await Task.Delay(Random.Shared.Next(5, 15 * tentativa), ct);
            }
        }
    }
}
