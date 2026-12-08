using Happymeal.Messaging.Correlation;

namespace Happymeal.API.Middleware;

/// <summary>Adds the correlation id of the request to everything it logs.</summary>
internal sealed class CorrelationLogScopeMiddleware(
    RequestDelegate next,
    ILogger<CorrelationLogScopeMiddleware> logger)
{
    public async Task InvokeAsync(
        HttpContext context,
        ICorrelationContext correlationContext)
    {
        using var logScope = logger.BeginCorrelationScope(correlationContext.CorrelationId);
        await next(context);
    }
}
