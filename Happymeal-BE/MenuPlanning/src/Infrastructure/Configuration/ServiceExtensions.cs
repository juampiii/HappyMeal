using Happymeal.Contracts;
using Happymeal.MenuPlanning.Application.Common.Interfaces;
using Happymeal.MenuPlanning.Infrastructure.Authentication;
using Happymeal.MenuPlanning.Infrastructure.Database;
using Happymeal.MenuPlanning.Infrastructure.Messaging;
using Happymeal.MenuPlanning.Infrastructure.Repositories;
using Happymeal.Messaging.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Happymeal.MenuPlanning.Infrastructure.Configuration;

public static class ServiceExtensions
{
    public const string ConnectionStringName = "MenuPlanning";

    /// <summary>Name of this service in the queues it consumes, for example <c>menuplanning.recipe-published</c>.</summary>
    public const string MessagingServiceName = "menuplanning";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddInfrastructure(IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString(ConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is missing.");
            }

            services.AddDbContext<MenuPlanningDbContext>(options => options
                .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure())
                .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));

            services.AddSingleton(TimeProvider.System);
            services.AddScoped<IRecipeRepository, RecipeRepository>();
            services.AddScoped<IWeeklyMenuRepository, WeeklyMenuRepository>();
            services.AddScoped<IUnitOfWork, UnitOfWork>();

            // Without Messaging:Host the service starts and answers as usual, and the messages wait in the broker.
            services
                .AddMessageConsumer<MenuPlanningDbContext, RecipePublishedIntegrationEvent, RecipePublishedHandler>(
                    configuration,
                    MessagingServiceName)
                .AddMessageConsumer<MenuPlanningDbContext, RecipeHiddenIntegrationEvent, RecipeHiddenHandler>(
                    configuration,
                    MessagingServiceName);

            services.AddSingleton<IValidateOptions<SessionValidationOptions>, SessionValidationOptionsValidator>();
            services.AddOptions<SessionValidationOptions>()
                .Bind(configuration.GetSection(SessionValidationOptions.SectionName))
                .ValidateOnStart();

            // Only the database: the service answers /health while the API is down.
            services.AddHealthChecks()
                .AddDbContextCheck<MenuPlanningDbContext>();

            return services;
        }
    }
}
