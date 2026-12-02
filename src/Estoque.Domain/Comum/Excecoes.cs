namespace Estoque.Domain.Comum;

/// <summary>Violação de uma regra de negócio. A API traduz para 422.</summary>
public class RegraDeNegocioException(string codigo, string mensagem) : Exception(mensagem)
{
    public string Codigo { get; } = codigo;
}

/// <summary>Recurso inexistente. A API traduz para 404.</summary>
public class NaoEncontradoException(string recurso, object id)
    : Exception($"{recurso} '{id}' não encontrado(a).")
{
    public string Recurso { get; } = recurso;
}

/// <summary>Conflito de estado (duplicidade, concorrência esgotada). A API traduz para 409.</summary>
public class ConflitoException(string codigo, string mensagem) : Exception(mensagem)
{
    public string Codigo { get; } = codigo;
}

internal static class Garantir
{
    public static void QuantidadePositiva(decimal quantidade)
    {
        if (quantidade <= 0)
            throw new RegraDeNegocioException("quantidade_invalida", "A quantidade deve ser maior que zero.");
    }

    public static string Texto(string? valor, string campo, int max)
    {
        if (string.IsNullOrWhiteSpace(valor))
            throw new RegraDeNegocioException("campo_obrigatorio", $"O campo '{campo}' é obrigatório.");
        valor = valor.Trim();
        if (valor.Length > max)
            throw new RegraDeNegocioException("campo_muito_longo", $"O campo '{campo}' aceita no máximo {max} caracteres.");
        return valor;
    }
}
