using System.Data.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using SunatBilling.Application.Abstractions;

namespace SunatBilling.WebApi.Infrastructure;

public sealed partial class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IDatabaseErrorInspector database) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, code, detail) = exception switch
        {
            BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } =>
                (StatusCodes.Status413PayloadTooLarge, "Request.TooLarge", "The request body is too large."),
            BadHttpRequestException => (StatusCodes.Status400BadRequest, "Request.Invalid", "The request could not be read."),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Concurrency.Conflict", "The resource changed, try again."),
            _ => (StatusCodes.Status500InternalServerError, "Server.Unexpected", "An unexpected error happened.")
        };

        if (status == StatusCodes.Status500InternalServerError)
        {
            // Database messages may carry values, so only the constraint name is logged for them
            if (exception is DbUpdateException || exception.GetBaseException() is DbException)
            {
                LogDatabase(logger, database.Describe(exception), httpContext.TraceIdentifier);
            }
            else
            {
                LogUnexpected(logger, exception, httpContext.TraceIdentifier);
            }
        }

        await Problems.WriteAsync(httpContext, status, code, detail);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled error in request {TraceId}")]
    private static partial void LogUnexpected(ILogger logger, Exception exception, string traceId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Database error {Failure} in request {TraceId}")]
    private static partial void LogDatabase(ILogger logger, string failure, string traceId);
}
