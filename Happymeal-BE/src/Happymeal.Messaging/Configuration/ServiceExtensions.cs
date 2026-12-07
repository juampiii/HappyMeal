using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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
    }
}
