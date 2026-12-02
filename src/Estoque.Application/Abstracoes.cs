using Estoque.Domain;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Application;

/// <summary>
/// Porta de persistência usada pelos casos de uso. Expõe DbSets (decisão pragmática registrada no ADR 0002):
/// evita repositórios genéricos que só repassam chamadas ao EF, mantendo o Domain livre de EF.
/// </summary>
public interface IAppDbContext
{
    DbSet<Produto> Produtos { get; }
    DbSet<Deposito> Depositos { get; }
    DbSet<Categoria> Categorias { get; }
    DbSet<Fornecedor> Fornecedores { get; }
    DbSet<Saldo> Saldos { get; }
    DbSet<Movimentacao> Movimentacoes { get; }
    DbSet<Reserva> Reservas { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Descarta entidades rastreadas para que uma nova tentativa recarregue o estado do banco.</summary>
    void DescartarAlteracoes();

    /// <summary>True para conflito de RowVersion ou violação de chave única (corrida entre requisições).</summary>
    bool EhConflitoDeConcorrencia(DbUpdateException ex);

    bool EhViolacaoDeUnicidade(DbUpdateException ex);
}

public interface IUsuarioAtual
{
    string Nome { get; }
}

public sealed record Pagina<T>(IReadOnlyList<T> Itens, int NumeroPagina, int TamanhoPagina, int Total);

public static class PaginacaoExtensions
{
    public const int TamanhoMaximo = 200;

    public static async Task<Pagina<T>> PaginarAsync<T>(this IQueryable<T> consulta, int pagina, int tamanho, CancellationToken ct)
    {
        pagina = Math.Max(1, pagina);
        tamanho = Math.Clamp(tamanho, 1, TamanhoMaximo);
        var total = await consulta.CountAsync(ct);
        var itens = await consulta.Skip((pagina - 1) * tamanho).Take(tamanho).ToListAsync(ct);
        return new Pagina<T>(itens, pagina, tamanho, total);
    }
}
