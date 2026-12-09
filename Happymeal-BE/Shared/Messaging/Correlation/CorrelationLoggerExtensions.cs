using Microsoft.Extensions.Logging;

namespace Happymeal.Messaging.Correlation;

public static class CorrelationLoggerExtensions
{
    extension(ILogger logger)
    {
        /// <summary>
        /// Adds the correlation id to everything that is logged until the scope is disposed. A log provider only
        /// shows it when it includes scopes.
        /// </summary>
        public IDisposable? BeginCorrelationScope(object? correlationId)
        {
            return logger.BeginScope("CorrelationId:{CorrelationId}", correlationId);
        }
    }
}
