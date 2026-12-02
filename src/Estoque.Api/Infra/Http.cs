using System.Text.RegularExpressions;
using Estoque.Domain.Comum;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Serilog.Context;

namespace Estoque.Api.Infra;

/// <summary>Traduz exceções em ProblemDetails (RFC 9457) com um código estável para o cliente tratar.</summary>
internal sealed partial class TratadorDeExcecoes(IProblemDetailsService problemDetails, ILogger<TratadorDeExcecoes> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        var (status, titulo, codigo) = exception switch
        {
            RegraDeNegocioException e => (StatusCodes.Status422UnprocessableEntity, "Regra de negócio violada", e.Codigo),
            NaoEncontradoException => (StatusCodes.Status404NotFound, "Recurso não encontrado", "nao_encontrado"),
            ConflitoException e => (StatusCodes.Status409Conflict, "Conflito", e.Codigo),
            ValidationException => (StatusCodes.Status400BadRequest, "Requisição inválida", "validacao"),
            BadHttpRequestException => (StatusCodes.Status400BadRequest, "Requisição inválida", "requisicao_malformada"),
            OperationCanceledException when http.RequestAborted.IsCancellationRequested => (499, "Requisição cancelada", "cancelada"),
            _ => (StatusCodes.Status500InternalServerError, "Erro interno", "erro_interno")
        };

        if (status == StatusCodes.Status500InternalServerError)
            LogErroInesperado(logger, exception);

        http.Response.StatusCode = status;
        var problema = new ProblemDetails
        {
            Status = status,
            Title = titulo,
            // Detalhe de exceção não esperada nunca vai para o cliente (pode vazar dado interno).
            Detail = status == StatusCodes.Status500InternalServerError ? "Ocorreu um erro inesperado." : exception.Message,
            Extensions = { ["codigo"] = codigo }
        };
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext { HttpContext = http, ProblemDetails = problema, Exception = exception });
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Erro não tratado")]
    private static partial void LogErroInesperado(ILogger logger, Exception ex);
}

/// <summary>Valida o corpo da requisição com o IValidator&lt;T&gt; registrado e devolve 400 com os erros por campo.</summary>
internal sealed class ValidacaoFilter<T> : IEndpointFilter where T : class
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var validador = context.HttpContext.RequestServices.GetService<IValidator<T>>();
        var argumento = context.Arguments.OfType<T>().FirstOrDefault();
        if (validador is not null && argumento is not null)
        {
            var resultado = await validador.ValidateAsync(argumento, context.HttpContext.RequestAborted);
            if (!resultado.IsValid)
                return TypedResults.ValidationProblem(resultado.ToDictionary(), title: "Requisição inválida",
                    extensions: new Dictionary<string, object?> { ["codigo"] = "validacao" });
        }
        return await next(context);
    }
}

/// <summary>Propaga X-Correlation-Id em logs e na resposta para rastrear uma operação ponta a ponta.</summary>
internal sealed partial class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string Cabecalho = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext http)
    {
        var recebido = http.Request.Headers[Cabecalho].ToString();
        var id = FormatoSeguro().IsMatch(recebido) ? recebido : Guid.NewGuid().ToString("N");
        http.TraceIdentifier = id;
        http.Response.Headers[Cabecalho] = id;
        using (LogContext.PushProperty("CorrelationId", id))
            await next(http);
    }

    [GeneratedRegex("^[A-Za-z0-9-]{8,64}$")]
    private static partial Regex FormatoSeguro();
}

public static class EndpointExtensions
{
    public static RouteHandlerBuilder ComValidacao<T>(this RouteHandlerBuilder builder) where T : class =>
        builder.AddEndpointFilter<ValidacaoFilter<T>>().ProducesValidationProblem();
}
