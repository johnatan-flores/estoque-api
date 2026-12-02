using Estoque.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Estoque.Infrastructure.Persistencia;

internal sealed class ProdutoConfig : IEntityTypeConfiguration<Produto>
{
    public void Configure(EntityTypeBuilder<Produto> b)
    {
        b.ToTable("Produtos");
        b.HasKey(x => x.Id);
        b.Property(x => x.Sku).HasMaxLength(40).IsRequired();
        b.HasIndex(x => x.Sku).IsUnique();
        b.Property(x => x.Nome).HasMaxLength(200).IsRequired();
        b.Property(x => x.Unidade).HasMaxLength(10).IsRequired();
        b.HasOne<Categoria>().WithMany().HasForeignKey(x => x.CategoriaId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("CK_Produtos_EstoqueMinimo", "[EstoqueMinimo] >= 0"));
    }
}

internal sealed class DepositoConfig : IEntityTypeConfiguration<Deposito>
{
    public void Configure(EntityTypeBuilder<Deposito> b)
    {
        b.ToTable("Depositos");
        b.HasKey(x => x.Id);
        b.Property(x => x.Nome).HasMaxLength(120).IsRequired();
    }
}

internal sealed class CategoriaConfig : IEntityTypeConfiguration<Categoria>
{
    public void Configure(EntityTypeBuilder<Categoria> b)
    {
        b.ToTable("Categorias");
        b.HasKey(x => x.Id);
        b.Property(x => x.Nome).HasMaxLength(120).IsRequired();
        b.HasIndex(x => x.Nome).IsUnique();
    }
}

internal sealed class FornecedorConfig : IEntityTypeConfiguration<Fornecedor>
{
    public void Configure(EntityTypeBuilder<Fornecedor> b)
    {
        b.ToTable("Fornecedores");
        b.HasKey(x => x.Id);
        b.Property(x => x.Nome).HasMaxLength(200).IsRequired();
        b.Property(x => x.Documento).HasMaxLength(14).IsFixedLength();
    }
}

internal sealed class SaldoConfig : IEntityTypeConfiguration<Saldo>
{
    public void Configure(EntityTypeBuilder<Saldo> b)
    {
        b.ToTable("Saldos", t =>
        {
            // Defesa em profundidade: mesmo que uma regra falhe no código, o banco recusa saldo inválido.
            t.HasCheckConstraint("CK_Saldos_FisicaNaoNegativa", "[QuantidadeFisica] >= 0");
            t.HasCheckConstraint("CK_Saldos_ReservadaValida", "[QuantidadeReservada] >= 0 AND [QuantidadeReservada] <= [QuantidadeFisica]");
        });
        b.HasKey(x => new { x.ProdutoId, x.DepositoId });
        b.Property(x => x.RowVersion).IsRowVersion();
        b.Ignore(x => x.QuantidadeDisponivel);
        b.HasOne<Produto>().WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Deposito>().WithMany().HasForeignKey(x => x.DepositoId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MovimentacaoConfig : IEntityTypeConfiguration<Movimentacao>
{
    public void Configure(EntityTypeBuilder<Movimentacao> b)
    {
        b.ToTable("Movimentacoes", t =>
        {
            t.HasCheckConstraint("CK_Movimentacoes_Quantidade", "[Quantidade] > 0");
            t.HasCheckConstraint("CK_Movimentacoes_Deposito", "[DepositoOrigemId] IS NOT NULL OR [DepositoDestinoId] IS NOT NULL");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Tipo).HasConversion<byte>();
        b.Property(x => x.Motivo).HasMaxLength(500);
        b.Property(x => x.Usuario).HasMaxLength(120).IsRequired();
        b.Property(x => x.ChaveIdempotencia).HasMaxLength(100);
        b.Property(x => x.HashRequisicao).HasMaxLength(64).IsFixedLength();

        b.HasOne<Produto>().WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Deposito>().WithMany().HasForeignKey(x => x.DepositoOrigemId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Deposito>().WithMany().HasForeignKey(x => x.DepositoDestinoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Fornecedor>().WithMany().HasForeignKey(x => x.FornecedorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Reserva>().WithMany().HasForeignKey(x => x.ReservaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Movimentacao>().WithMany().HasForeignKey(x => x.MovimentacaoEstornadaId).OnDelete(DeleteBehavior.Restrict);

        // Extrato por produto, mais recente primeiro (consulta mais frequente). Ver ADR 0004.
        b.HasIndex(x => new { x.ProdutoId, x.CriadoEm }).IsDescending(false, true)
            .IncludeProperties(x => new { x.Tipo, x.Quantidade, x.DepositoOrigemId, x.DepositoDestinoId });
        b.HasIndex(x => new { x.DepositoOrigemId, x.CriadoEm });
        b.HasIndex(x => new { x.DepositoDestinoId, x.CriadoEm });
        // Idempotência e "estornar só uma vez" garantidos pelo banco, inclusive sob concorrência.
        b.HasIndex(x => x.ChaveIdempotencia).IsUnique().HasFilter("[ChaveIdempotencia] IS NOT NULL");
        b.HasIndex(x => x.MovimentacaoEstornadaId).IsUnique().HasFilter("[MovimentacaoEstornadaId] IS NOT NULL");
        b.HasIndex(x => x.ReservaId).IsUnique().HasFilter("[ReservaId] IS NOT NULL");
    }
}

internal sealed class ReservaConfig : IEntityTypeConfiguration<Reserva>
{
    public void Configure(EntityTypeBuilder<Reserva> b)
    {
        b.ToTable("Reservas", t => t.HasCheckConstraint("CK_Reservas_Quantidade", "[Quantidade] > 0"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Status).HasConversion<byte>();
        b.Property(x => x.PedidoRef).HasMaxLength(60).IsRequired();
        b.Property(x => x.Usuario).HasMaxLength(120).IsRequired();
        b.HasOne<Produto>().WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Deposito>().WithMany().HasForeignKey(x => x.DepositoId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.Status, x.ExpiraEm });
        b.HasIndex(x => x.PedidoRef);
    }
}
