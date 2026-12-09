using Happymeal.Contracts;
using Happymeal.MenuPlanning.Application.Common;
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

    /// <summary>Setting with the id of the time zone in which "today" and the weeks are computed.</summary>
    public const string TimeZoneSettingName = "MenuPlanning:TimeZone";

    /// <summary>Fails at startup, and not on the first request, when the zone is unknown to the system.</summary>
    private static TimeZoneInfo ReadTimeZone(IConfiguration configuration)
    {
        var id = configuration[TimeZoneSettingName];
        if (string.IsNullOrWhiteSpace(id))
        {
            id = MenuCalendar.DefaultTimeZoneId;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id.Trim());
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new InvalidOperationException($"The time zone '{id}' of '{TimeZoneSettingName}' is not known.", exception);
        }
    }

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
            var timeZone = ReadTimeZone(configuration);
            services.AddSingleton(provider => new MenuCalendar(provider.GetRequiredService<TimeProvider>(), timeZone));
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
