using Happymeal.Common.IntegrationEvents;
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
        /// <summary>Registers <see cref="IMessagePublisher"/>. It does not connect until the first publish.</summary>
        public IServiceCollection AddMessagePublisher(IConfiguration configuration)
        {
            services.AddOptions<MessagingOptions>()
                .Bind(configuration.GetSection(MessagingOptions.SectionName));

            services.AddSingleton<IMessagePublisher, RabbitMqMessagePublisher>();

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
                .ValidateOnStart();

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
