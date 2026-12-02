using Estoque.Application.Cadastros;
using Estoque.Application.Movimentacoes;
using Estoque.Application.Reservas;
using Estoque.Application.Saldos;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Estoque.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ProdutoService>();
        services.AddScoped<CadastrosBasicosService>();
        services.AddScoped<MovimentacaoService>();
        services.AddScoped<SaldoService>();
        services.AddScoped<ReservaService>();
        services.AddValidatorsFromAssemblyContaining<EntradaValidator>(includeInternalTypes: false);
        return services;
    }
}
