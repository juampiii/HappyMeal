using Happymeal.MenuPlanning.Application.Features.Recipes.Queries.GetAvailableRecipes;
using Microsoft.Extensions.DependencyInjection;

namespace Happymeal.MenuPlanning.Application.Configuration;

public static class ServiceExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddApplicationServices()
        {
            services.AddScoped<GetAvailableRecipesFeature.Handler>();

            return services;
        }
    }
}
