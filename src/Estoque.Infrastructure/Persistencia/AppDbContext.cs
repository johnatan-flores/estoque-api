using Estoque.Application;
using Estoque.Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Infrastructure.Persistencia;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    // 2627 = violação de PK/UNIQUE constraint; 2601 = violação de índice único.
    private static readonly int[] CodigosUnicidade = [2627, 2601];

    public DbSet<Produto> Produtos => Set<Produto>();
    public DbSet<Deposito> Depositos => Set<Deposito>();
    public DbSet<Categoria> Categorias => Set<Categoria>();
    public DbSet<Fornecedor> Fornecedores => Set<Fornecedor>();
    public DbSet<Saldo> Saldos => Set<Saldo>();
    public DbSet<Movimentacao> Movimentacoes => Set<Movimentacao>();
    public DbSet<Reserva> Reservas => Set<Reserva>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Quantidades: 3 casas decimais cobrem kg/litro sem erro de ponto flutuante.
        configurationBuilder.Properties<decimal>().HavePrecision(18, 3);
    }

    public void DescartarAlteracoes() => ChangeTracker.Clear();

    public bool EhConflitoDeConcorrencia(DbUpdateException ex) => ex is DbUpdateConcurrencyException || EhViolacaoDeUnicidade(ex);

    public bool EhViolacaoDeUnicidade(DbUpdateException ex) =>
        ex.InnerException is SqlException sql && CodigosUnicidade.Contains(sql.Number);
}
