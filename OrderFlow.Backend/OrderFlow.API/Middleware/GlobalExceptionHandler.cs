using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using OrderFlow.Application.Exceptions;

namespace OrderFlow.API.Middleware;

public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly IProblemDetailsService _problemDetailsService;
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(
        IProblemDetailsService problemDetailsService,
        ILogger<GlobalExceptionHandler> logger)
    {
        _problemDetailsService = problemDetailsService;
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            _logger.LogDebug(
                "Request {Method} {Path} was cancelled by the client.",
                httpContext.Request.Method,
                httpContext.Request.Path);

            httpContext.Response.StatusCode = 499;
            return true;
        }

        var (statusCode, title, detail, problemDetails) = MapException(exception);

        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            _logger.LogError(
                exception,
                "Unhandled exception occurred for {Method} {Path}. TraceId: {TraceId}",
                httpContext.Request.Method,
                httpContext.Request.Path,
                httpContext.TraceIdentifier);
        }
        else
        {
            _logger.LogWarning(
                "Handled exception ({ExceptionType}) mapped to HTTP {StatusCode} for {Method} {Path}. TraceId: {TraceId}",
                exception.GetType().Name,
                statusCode,
                httpContext.Request.Method,
                httpContext.Request.Path,
                httpContext.TraceIdentifier);
        }

        httpContext.Response.StatusCode = statusCode;

        problemDetails.Status = statusCode;
        problemDetails.Title = title;
        problemDetails.Detail = detail;
        problemDetails.Instance = httpContext.Request.Path;

        return await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problemDetails
        });
    }

    private static (int StatusCode, string Title, string Detail, ProblemDetails ProblemDetails)
        MapException(Exception exception)
    {
        return exception switch
        {
            OrderValidationException validationEx => (
                StatusCodes.Status400BadRequest,
                "Validation failed",
                validationEx.Message,
                new ValidationProblemDetails(
                    validationEx.Errors.ToDictionary(kvp => kvp.Key, kvp => kvp.Value))),

            ArgumentException argumentEx => (
                StatusCodes.Status400BadRequest,
                "Invalid request",
                argumentEx.Message,
                new ProblemDetails()),

            OrderNotFoundException notFoundEx => (
                StatusCodes.Status404NotFound,
                "Order not found",
                notFoundEx.Message,
                new ProblemDetails()),

            KeyNotFoundException keyNotFoundEx => (
                StatusCodes.Status404NotFound,
                "Resource not found",
                keyNotFoundEx.Message,
                new ProblemDetails()),

            BadHttpRequestException badRequestEx => (
                badRequestEx.StatusCode,
                "Bad request",
                "The request could not be understood by the server.",
                new ProblemDetails()),

            _ => (
                StatusCodes.Status500InternalServerError,
                "Internal server error",
                "An unexpected error occurred. Please try again later.",
                new ProblemDetails())
        };
    }
}
