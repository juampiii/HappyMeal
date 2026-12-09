using Microsoft.Extensions.DependencyInjection;

namespace Happymeal.MenuPlanning.Application.Configuration;

public static class ServiceExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddApplicationServices()
        {
            return services;
        }
    }
}
