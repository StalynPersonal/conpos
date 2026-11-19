using ConPOS.Comun.Dominio.Excepciones;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;

namespace ConPOS.Servidor.WebApi.Middlewares;

/// <summary>Convierte cualquier excepción en una respuesta ProblemDetails.</summary>
internal sealed class ManejadorGlobalExcepciones(
    IProblemDetailsService problemDetails,
    ILogger<ManejadorGlobalExcepciones> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (estado, titulo) = exception switch
        {
            ValidationException => (StatusCodes.Status400BadRequest, "Datos inválidos"),
            DominioException => (StatusCodes.Status422UnprocessableEntity, "Regla de negocio no cumplida"),
            _ => (StatusCodes.Status500InternalServerError, "Error interno del servidor"),
        };

        if (estado == StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Error no controlado en {Ruta}", httpContext.Request.Path);
        }
        else
        {
            logger.LogWarning("{Titulo}: {Mensaje}", titulo, exception.Message);
        }

        httpContext.Response.StatusCode = estado;

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails =
            {
                Status = estado,
                Title = titulo,
                Detail = estado == StatusCodes.Status500InternalServerError ? null : exception.Message,
            },
        });
    }
}
