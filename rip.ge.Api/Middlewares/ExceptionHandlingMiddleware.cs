using System.Net;
using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Http;

namespace rip.ge.Api.Middlewares;

public class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task Invoke(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            if (ex is not ValidationException)
                logger.LogError(ex, "Exception occurs");
            await HandleExceptionAsync(context, ex);
        }
    }

    private static Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        if (exception is ValidationException validationException)
            return HandleValidationExceptionAsync(context, validationException);

        var statusCode = exception is UnauthorizedAccessException
            ? (int)HttpStatusCode.Unauthorized
            : (int)HttpStatusCode.InternalServerError;

        var response = new
        {
            error = exception.Message,
            stackTrace = exception.StackTrace
        };

        var payload = JsonSerializer.Serialize(response);

        context.Response.ContentType = "application/json";
        context.Response.StatusCode = statusCode;

        return context.Response.WriteAsync(payload);
    }
    
    private static Task HandleValidationExceptionAsync(HttpContext context, ValidationException exception)
    {
        var response = new
        {
            error = "Validation failed",
            errors = exception.Errors.Select(e => new { e.PropertyName, e.ErrorMessage })
        };

        var payload = JsonSerializer.Serialize(response);

        context.Response.ContentType = "application/json";
        context.Response.StatusCode = (int)HttpStatusCode.BadRequest;

        return context.Response.WriteAsync(payload);
    }
}
