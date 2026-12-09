using Happymeal.MenuPlanning.Infrastructure.Authentication;
using Happymeal.MenuPlanning.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Happymeal.MenuPlanning.Infrastructure.Configuration;

public static class ServiceExtensions
{
    public const string ConnectionStringName = "MenuPlanning";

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
