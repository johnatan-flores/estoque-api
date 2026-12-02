using Estoque.Domain.Comum;

namespace Estoque.Domain;

public sealed class Produto
{
    private Produto() { } // EF Core

    public Guid Id { get; private set; }
    public string Sku { get; private set; } = default!;
    public string Nome { get; private set; } = default!;
    public string Unidade { get; private set; } = default!;
    public decimal EstoqueMinimo { get; private set; }
    public Guid? CategoriaId { get; private set; }
    public bool Ativo { get; private set; }
    public DateTimeOffset CriadoEm { get; private set; }

    public static Produto Criar(string sku, string nome, string unidade, decimal estoqueMinimo, Guid? categoriaId, DateTimeOffset agora)
    {
        var produto = new Produto { Id = Guid.CreateVersion7(), Sku = Garantir.Texto(sku, "sku", 40).ToUpperInvariant(), Ativo = true, CriadoEm = agora };
        produto.Atualizar(nome, unidade, estoqueMinimo, categoriaId);
        return produto;
    }

    public void Atualizar(string nome, string unidade, decimal estoqueMinimo, Guid? categoriaId)
    {
        if (estoqueMinimo < 0)
            throw new RegraDeNegocioException("estoque_minimo_invalido", "O estoque mínimo não pode ser negativo.");
        Nome = Garantir.Texto(nome, "nome", 200);
        Unidade = Garantir.Texto(unidade, "unidade", 10).ToUpperInvariant();
        EstoqueMinimo = estoqueMinimo;
        CategoriaId = categoriaId;
    }

    public void Inativar() => Ativo = false;

    public void GarantirAtivo()
    {
        if (!Ativo)
            throw new RegraDeNegocioException("produto_inativo", $"O produto '{Sku}' está inativo e não aceita movimentações.");
    }
}

public sealed class Deposito
{
    private Deposito() { }

    public Guid Id { get; private set; }
    public string Nome { get; private set; } = default!;
    public bool Ativo { get; private set; }

    public static Deposito Criar(string nome) =>
        new() { Id = Guid.CreateVersion7(), Nome = Garantir.Texto(nome, "nome", 120), Ativo = true };

    public void Inativar() => Ativo = false;

    public void GarantirAtivo()
    {
        if (!Ativo)
            throw new RegraDeNegocioException("deposito_inativo", $"O depósito '{Nome}' está inativo.");
    }
}

public sealed class Categoria
{
    private Categoria() { }

    public Guid Id { get; private set; }
    public string Nome { get; private set; } = default!;

    public static Categoria Criar(string nome) =>
        new() { Id = Guid.CreateVersion7(), Nome = Garantir.Texto(nome, "nome", 120) };
}

public sealed class Fornecedor
{
    private Fornecedor() { }

    public Guid Id { get; private set; }
    public string Nome { get; private set; } = default!;
    /// <summary>CNPJ apenas com dígitos. Em dados de exemplo, use valores fictícios.</summary>
    public string? Documento { get; private set; }

    public static Fornecedor Criar(string nome, string? documento)
    {
        var digitos = documento is null ? null : new string(documento.Where(char.IsDigit).ToArray());
        if (digitos is { Length: not 14 })
            throw new RegraDeNegocioException("documento_invalido", "O CNPJ deve ter 14 dígitos.");
        return new() { Id = Guid.CreateVersion7(), Nome = Garantir.Texto(nome, "nome", 200), Documento = digitos };
    }
}
