using Happymeal.Common.IntegrationEvents;
using Happymeal.Messaging.Consuming;
using Happymeal.Messaging.Correlation;
using Happymeal.Messaging.Inbox;
using Happymeal.Messaging.Outbox;
using Happymeal.Messaging.Publishing;
using Happymeal.Messaging.RabbitMq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Happymeal.Messaging.Configuration;

public static class ServiceExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>Registers <see cref="ICorrelationContext"/>. The outbox and the consumers already do.</summary>
        public IServiceCollection AddCorrelationContext()
        {
            services.TryAddScoped<CorrelationContext>();
            services.TryAddScoped<ICorrelationContext>(
                provider => provider.GetRequiredService<CorrelationContext>());

            return services;
        }

        /// <summary>Registers <see cref="IMessagePublisher"/>. It does not connect until the first publish.</summary>
        public IServiceCollection AddMessagePublisher(IConfiguration configuration)
        {
            services.AddOptions<MessagingOptions>()
                .Bind(configuration.GetSection(MessagingOptions.SectionName));

            services.TryAddSingleton<RabbitMqMessagePublisher>();
            services.TryAddSingleton<IMessagePublisher>(
                provider => provider.GetRequiredService<RabbitMqMessagePublisher>());

            return services;
        }

        /// <summary>
        /// Registers <see cref="IOutbox{TDbContext}"/> and publishes the outbox of <typeparamref name="TDbContext"/>
        /// in the background. The context must be registered by the caller and include the outbox
        /// (<see cref="OutboxModelBuilderExtensions.AddOutbox"/>). It also registers <see cref="IMessagePublisher"/>
        /// and <see cref="ICorrelationContext"/>. The host starts without a broker, and messages wait.
        /// </summary>
        public IServiceCollection AddOutboxDispatcher<TDbContext>(IConfiguration configuration)
            where TDbContext : DbContext
        {
            services.AddOptions<OutboxOptions>()
                .Bind(configuration.GetSection(OutboxOptions.SectionName))
                .Validate(
                    options => options.PollInterval >= TimeSpan.FromSeconds(1)
                        && options.PollInterval <= TimeSpan.FromHours(1),
                    $"{OutboxOptions.SectionName}:{nameof(OutboxOptions.PollInterval)} must be between 1 second and 1 hour.")
                .Validate(
                    options => options.BatchSize is >= 1 and <= 500,
                    $"{OutboxOptions.SectionName}:{nameof(OutboxOptions.BatchSize)} must be between 1 and 500.")
                .Validate(
                    options => options.MaxAttempts is >= 1 and <= 100,
                    $"{OutboxOptions.SectionName}:{nameof(OutboxOptions.MaxAttempts)} must be between 1 and 100.")
                .Validate(
                    options => options.ClaimTimeout >= TimeSpan.FromSeconds(10)
                        && options.ClaimTimeout <= TimeSpan.FromHours(1),
                    $"{OutboxOptions.SectionName}:{nameof(OutboxOptions.ClaimTimeout)} must be between 10 seconds and 1 hour.")
                .ValidateOnStart();

            services.TryAddSingleton(TimeProvider.System);
            services.AddMessagePublisher(configuration);
            services.AddCorrelationContext();
            services.TryAddScoped<IOutbox<TDbContext>, EfOutbox<TDbContext>>();
            services.AddHostedService<OutboxDispatcher<TDbContext>>();

            return services;
        }

        /// <summary>
        /// Consumes the messages of <typeparamref name="TEvent"/> from the queue of <paramref name="service"/>.
        /// <typeparamref name="TDbContext"/> must be registered by the caller and include the inbox
        /// (<see cref="InboxModelBuilderExtensions.AddInbox"/>).
        /// </summary>
        public IServiceCollection AddMessageConsumer<TDbContext, TEvent, THandler>(
            IConfiguration configuration,
            string service)
            where TDbContext : DbContext
            where TEvent : IIntegrationEvent
            where THandler : class, IMessageHandler<TEvent>
        {
            services.AddOptions<MessagingOptions>()
                .Bind(configuration.GetSection(MessagingOptions.SectionName))
                .Validate(
                    options => options.RetryBaseDelay >= TimeSpan.Zero
                        && options.RetryBaseDelay <= MessagingOptions.MaxRetryBaseDelay,
                    $"{MessagingOptions.SectionName}:{nameof(MessagingOptions.RetryBaseDelay)} must be between "
                        + $"{TimeSpan.Zero} and {MessagingOptions.MaxRetryBaseDelay}.")
                .Validate(
                    options => options.HandlerTimeout > TimeSpan.Zero
                        && options.HandlerTimeout <= MessagingOptions.MaxHandlerTimeout,
                    $"{MessagingOptions.SectionName}:{nameof(MessagingOptions.HandlerTimeout)} must be more than "
                        + $"{TimeSpan.Zero} and at most {MessagingOptions.MaxHandlerTimeout}.")
                .ValidateOnStart();

            services.AddCorrelationContext();
            services.TryAddScoped<THandler>();

            var endpoint = new ConsumerEndpoint(
                Queue: MessagingTopology.ConsumerQueue(service, TEvent.MessageType),
                MessageType: TEvent.MessageType);
            // Not AddHostedService: it would keep only one of two consumers with the same type arguments.
            services.AddSingleton<IHostedService>(provider =>
                ActivatorUtilities.CreateInstance<RabbitMqConsumer<TDbContext, TEvent, THandler>>(provider, endpoint));

            return services;
        }
    }
}
