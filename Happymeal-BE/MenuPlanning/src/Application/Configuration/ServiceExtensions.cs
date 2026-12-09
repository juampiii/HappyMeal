using Happymeal.MenuPlanning.Application.Features.Menus.Commands.AddPlannedRecipe;
using Happymeal.MenuPlanning.Application.Features.Menus.Commands.ChangeServings;
using Happymeal.MenuPlanning.Application.Features.Menus.Commands.RemovePlannedRecipe;
using Happymeal.MenuPlanning.Application.Features.Menus.Commands.ReplacePlannedRecipe;
using Happymeal.MenuPlanning.Application.Features.Menus.Queries.GetWeek;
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
            services.AddScoped<GetWeekFeature.Handler>();
            services.AddScoped<AddPlannedRecipeFeature.Handler>();
            services.AddScoped<ChangeServingsFeature.Handler>();
            services.AddScoped<ReplacePlannedRecipeFeature.Handler>();
            services.AddScoped<RemovePlannedRecipeFeature.Handler>();

            return services;
        }
    }
}
