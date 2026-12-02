using Estoque.Domain;
using FluentValidation;

namespace Estoque.Application.Movimentacoes;

public sealed record EntradaRequest(Guid ProdutoId, Guid DepositoId, decimal Quantidade, Guid? FornecedorId);
public sealed record SaidaRequest(Guid ProdutoId, Guid DepositoId, decimal Quantidade, string? Motivo);
public sealed record TransferenciaRequest(Guid ProdutoId, Guid DepositoOrigemId, Guid DepositoDestinoId, decimal Quantidade);
public sealed record AjusteRequest(Guid ProdutoId, Guid DepositoId, decimal QuantidadeContada, string Motivo);
public sealed record EstornoRequest(string Motivo);

public sealed record MovimentacaoDto(
    Guid Id, string Tipo, Guid ProdutoId, Guid? DepositoOrigemId, Guid? DepositoDestinoId, decimal Quantidade,
    string? Motivo, string Usuario, DateTimeOffset CriadoEm, Guid? FornecedorId, Guid? ReservaId, Guid? MovimentacaoEstornadaId)
{
    public static MovimentacaoDto De(Movimentacao m) => new(
        m.Id, m.Tipo.ToString(), m.ProdutoId, m.DepositoOrigemId, m.DepositoDestinoId, m.Quantidade,
        m.Motivo, m.Usuario, m.CriadoEm, m.FornecedorId, m.ReservaId, m.MovimentacaoEstornadaId);
}

/// <param name="Repetida">True quando a resposta veio de uma requisição anterior com a mesma Idempotency-Key.</param>
public sealed record ResultadoMovimentacao(MovimentacaoDto Movimentacao, bool Repetida);

public sealed record FiltroExtrato(
    Guid? ProdutoId, Guid? DepositoId, TipoMovimentacao? Tipo, DateTimeOffset? De, DateTimeOffset? Ate,
    int Pagina = 1, int Tamanho = 50);

internal static class RegrasComuns
{
    public static IRuleBuilderOptions<T, decimal> QuantidadeValida<T>(this IRuleBuilder<T, decimal> regra) =>
        regra.GreaterThan(0).PrecisionScale(18, 3, ignoreTrailingZeros: true);
}

public sealed class EntradaValidator : AbstractValidator<EntradaRequest>
{
    public EntradaValidator()
    {
        RuleFor(x => x.ProdutoId).NotEmpty();
        RuleFor(x => x.DepositoId).NotEmpty();
        RuleFor(x => x.Quantidade).QuantidadeValida();
    }
}

public sealed class SaidaValidator : AbstractValidator<SaidaRequest>
{
    public SaidaValidator()
    {
        RuleFor(x => x.ProdutoId).NotEmpty();
        RuleFor(x => x.DepositoId).NotEmpty();
        RuleFor(x => x.Quantidade).QuantidadeValida();
        RuleFor(x => x.Motivo).MaximumLength(500);
    }
}

public sealed class TransferenciaValidator : AbstractValidator<TransferenciaRequest>
{
    public TransferenciaValidator()
    {
        RuleFor(x => x.ProdutoId).NotEmpty();
        RuleFor(x => x.DepositoOrigemId).NotEmpty();
        RuleFor(x => x.DepositoDestinoId).NotEmpty().NotEqual(x => x.DepositoOrigemId)
            .WithMessage("Origem e destino devem ser diferentes.");
        RuleFor(x => x.Quantidade).QuantidadeValida();
    }
}

public sealed class AjusteValidator : AbstractValidator<AjusteRequest>
{
    public AjusteValidator()
    {
        RuleFor(x => x.ProdutoId).NotEmpty();
        RuleFor(x => x.DepositoId).NotEmpty();
        RuleFor(x => x.QuantidadeContada).GreaterThanOrEqualTo(0).PrecisionScale(18, 3, ignoreTrailingZeros: true);
        RuleFor(x => x.Motivo).NotEmpty().MaximumLength(500);
    }
}

public sealed class EstornoValidator : AbstractValidator<EstornoRequest>
{
    public EstornoValidator() => RuleFor(x => x.Motivo).NotEmpty().MaximumLength(500);
}
