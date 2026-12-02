using Estoque.Domain;
using Estoque.Domain.Comum;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Application.Cadastros;

// ---------- Contratos ----------
public sealed record CriarProdutoRequest(string Sku, string Nome, string Unidade, decimal EstoqueMinimo, Guid? CategoriaId);
public sealed record AtualizarProdutoRequest(string Nome, string Unidade, decimal EstoqueMinimo, Guid? CategoriaId);
public sealed record ProdutoDto(Guid Id, string Sku, string Nome, string Unidade, decimal EstoqueMinimo, Guid? CategoriaId, bool Ativo)
{
    public static ProdutoDto De(Produto p) => new(p.Id, p.Sku, p.Nome, p.Unidade, p.EstoqueMinimo, p.CategoriaId, p.Ativo);
}

public sealed record CriarDepositoRequest(string Nome);
public sealed record DepositoDto(Guid Id, string Nome, bool Ativo);
public sealed record CriarCategoriaRequest(string Nome);
public sealed record CategoriaDto(Guid Id, string Nome);
public sealed record CriarFornecedorRequest(string Nome, string? Documento);
public sealed record FornecedorDto(Guid Id, string Nome, string? Documento);

// ---------- Validação de entrada (formato). Regras de negócio ficam no Domain. ----------
public sealed class CriarProdutoValidator : AbstractValidator<CriarProdutoRequest>
{
    public CriarProdutoValidator()
    {
        RuleFor(x => x.Sku).NotEmpty().MaximumLength(40).Matches("^[A-Za-z0-9._-]+$")
            .WithMessage("O SKU aceita apenas letras, números, ponto, hífen e sublinhado.");
        RuleFor(x => x.Nome).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Unidade).NotEmpty().MaximumLength(10);
        RuleFor(x => x.EstoqueMinimo).GreaterThanOrEqualTo(0).PrecisionScale(18, 3, ignoreTrailingZeros: true);
    }
}

public sealed class AtualizarProdutoValidator : AbstractValidator<AtualizarProdutoRequest>
{
    public AtualizarProdutoValidator()
    {
        RuleFor(x => x.Nome).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Unidade).NotEmpty().MaximumLength(10);
        RuleFor(x => x.EstoqueMinimo).GreaterThanOrEqualTo(0).PrecisionScale(18, 3, ignoreTrailingZeros: true);
    }
}

public sealed class CriarDepositoValidator : AbstractValidator<CriarDepositoRequest>
{
    public CriarDepositoValidator() => RuleFor(x => x.Nome).NotEmpty().MaximumLength(120);
}

public sealed class CriarCategoriaValidator : AbstractValidator<CriarCategoriaRequest>
{
    public CriarCategoriaValidator() => RuleFor(x => x.Nome).NotEmpty().MaximumLength(120);
}

public sealed class CriarFornecedorValidator : AbstractValidator<CriarFornecedorRequest>
{
    public CriarFornecedorValidator()
    {
        RuleFor(x => x.Nome).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Documento).MaximumLength(18);
    }
}

// ---------- Casos de uso ----------
public sealed class ProdutoService(IAppDbContext db, TimeProvider relogio)
{
    public async Task<ProdutoDto> CriarAsync(CriarProdutoRequest req, CancellationToken ct)
    {
        await GarantirCategoriaAsync(req.CategoriaId, ct);
        var produto = Produto.Criar(req.Sku, req.Nome, req.Unidade, req.EstoqueMinimo, req.CategoriaId, relogio.GetUtcNow());
        if (await db.Produtos.AnyAsync(p => p.Sku == produto.Sku, ct))
            throw SkuDuplicado(produto.Sku);

        db.Produtos.Add(produto);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (db.EhViolacaoDeUnicidade(ex))
        {
            throw SkuDuplicado(produto.Sku); // corrida entre dois cadastros simultâneos
        }
        return ProdutoDto.De(produto);
    }

    public async Task<ProdutoDto> AtualizarAsync(Guid id, AtualizarProdutoRequest req, CancellationToken ct)
    {
        var produto = await db.Produtos.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NaoEncontradoException("Produto", id);
        await GarantirCategoriaAsync(req.CategoriaId, ct);
        produto.Atualizar(req.Nome, req.Unidade, req.EstoqueMinimo, req.CategoriaId);
        await db.SaveChangesAsync(ct);
        return ProdutoDto.De(produto);
    }

    /// <summary>Só inativa produto sem saldo físico e sem reservas ativas, para não "esconder" estoque.</summary>
    public async Task InativarAsync(Guid id, CancellationToken ct)
    {
        var produto = await db.Produtos.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NaoEncontradoException("Produto", id);
        if (await db.Saldos.AnyAsync(s => s.ProdutoId == id && (s.QuantidadeFisica != 0 || s.QuantidadeReservada != 0), ct))
            throw new RegraDeNegocioException("produto_com_saldo", "Zere o saldo do produto (saída ou ajuste) antes de inativá-lo.");
        produto.Inativar();
        await db.SaveChangesAsync(ct);
    }

    public async Task<ProdutoDto> ObterAsync(Guid id, CancellationToken ct) =>
        ProdutoDto.De(await db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NaoEncontradoException("Produto", id));

    public Task<Pagina<ProdutoDto>> ListarAsync(string? busca, bool? ativo, int pagina, int tamanho, CancellationToken ct)
    {
        var consulta = db.Produtos.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = busca.Trim();
            consulta = consulta.Where(p => p.Sku.Contains(termo) || p.Nome.Contains(termo));
        }
        if (ativo is { } a) consulta = consulta.Where(p => p.Ativo == a);
        return consulta.OrderBy(p => p.Sku)
            .Select(p => new ProdutoDto(p.Id, p.Sku, p.Nome, p.Unidade, p.EstoqueMinimo, p.CategoriaId, p.Ativo))
            .PaginarAsync(pagina, tamanho, ct);
    }

    private async Task GarantirCategoriaAsync(Guid? categoriaId, CancellationToken ct)
    {
        if (categoriaId is { } id && !await db.Categorias.AnyAsync(c => c.Id == id, ct))
            throw new NaoEncontradoException("Categoria", id);
    }

    private static ConflitoException SkuDuplicado(string sku) => new("sku_duplicado", $"Já existe um produto com o SKU '{sku}'.");
}

public sealed class CadastrosBasicosService(IAppDbContext db)
{
    public async Task<DepositoDto> CriarDepositoAsync(CriarDepositoRequest req, CancellationToken ct)
    {
        var deposito = Deposito.Criar(req.Nome);
        db.Depositos.Add(deposito);
        await db.SaveChangesAsync(ct);
        return new DepositoDto(deposito.Id, deposito.Nome, deposito.Ativo);
    }

    public async Task<IReadOnlyList<DepositoDto>> ListarDepositosAsync(CancellationToken ct) =>
        await db.Depositos.AsNoTracking().OrderBy(d => d.Nome).Select(d => new DepositoDto(d.Id, d.Nome, d.Ativo)).ToListAsync(ct);

    public async Task InativarDepositoAsync(Guid id, CancellationToken ct)
    {
        var deposito = await db.Depositos.FirstOrDefaultAsync(d => d.Id == id, ct) ?? throw new NaoEncontradoException("Depósito", id);
        if (await db.Saldos.AnyAsync(s => s.DepositoId == id && (s.QuantidadeFisica != 0 || s.QuantidadeReservada != 0), ct))
            throw new RegraDeNegocioException("deposito_com_saldo", "Transfira ou zere o estoque do depósito antes de inativá-lo.");
        deposito.Inativar();
        await db.SaveChangesAsync(ct);
    }

    public async Task<CategoriaDto> CriarCategoriaAsync(CriarCategoriaRequest req, CancellationToken ct)
    {
        var categoria = Categoria.Criar(req.Nome);
        db.Categorias.Add(categoria);
        await db.SaveChangesAsync(ct);
        return new CategoriaDto(categoria.Id, categoria.Nome);
    }

    public async Task<IReadOnlyList<CategoriaDto>> ListarCategoriasAsync(CancellationToken ct) =>
        await db.Categorias.AsNoTracking().OrderBy(c => c.Nome).Select(c => new CategoriaDto(c.Id, c.Nome)).ToListAsync(ct);

    public async Task<FornecedorDto> CriarFornecedorAsync(CriarFornecedorRequest req, CancellationToken ct)
    {
        var fornecedor = Fornecedor.Criar(req.Nome, req.Documento);
        db.Fornecedores.Add(fornecedor);
        await db.SaveChangesAsync(ct);
        return new FornecedorDto(fornecedor.Id, fornecedor.Nome, fornecedor.Documento);
    }

    public async Task<IReadOnlyList<FornecedorDto>> ListarFornecedoresAsync(CancellationToken ct) =>
        await db.Fornecedores.AsNoTracking().OrderBy(f => f.Nome).Select(f => new FornecedorDto(f.Id, f.Nome, f.Documento)).ToListAsync(ct);
}
