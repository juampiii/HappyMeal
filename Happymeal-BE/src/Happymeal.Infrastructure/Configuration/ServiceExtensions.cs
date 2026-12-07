using Happymeal.Application.Common.Interfaces;
using Happymeal.Common.DomainEvents;
using Happymeal.Infrastructure.Authentication;
using Happymeal.Infrastructure.Database;
using Happymeal.Infrastructure.Database.Interceptors;
using Happymeal.Infrastructure.Household;
using Happymeal.Infrastructure.IntegrationEvents;
using Happymeal.Infrastructure.Outbox;
using Happymeal.Infrastructure.Recognition;
using Happymeal.Infrastructure.Repositories;
using Happymeal.Messaging.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Happymeal.Infrastructure.Configuration;

public static class ServiceExtensions
{
    public const string ConnectionStringName = "Happymeal";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddInfrastructure(IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString(ConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is missing.");
            }

            services.AddDbContext<HappymealDbContext>((serviceProvider, options) => options
                .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure())
                .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
                .AddInterceptors(serviceProvider.GetRequiredService<AuditableInterceptor>()));

            services
                .AddSingleton(TimeProvider.System)
                .AddScoped<AuditableInterceptor>()
                .AddScoped<IRecipeRepository, RecipeRepository>()
                .AddScoped<IHouseholdMemberRepository, HouseholdMemberRepository>()
                .AddScoped<IRefreshTokenRepository, RefreshTokenRepository>()
                .AddSingleton<JwtSigningKey>()
                .AddSingleton<IAccessTokenIssuer, AccessTokenIssuer>()
                .AddSingleton<IRefreshTokenSettings, JwtRefreshTokenSettings>()
                .AddScoped<HouseholdMemberSeeder>()
                .AddScoped<RecipeResender>()
                .AddSingleton<IGoogleJwtValidator, GoogleJwtValidator>()
                .AddSingleton<IGoogleTokenVerifier, GoogleTokenVerifier>()
                .AddScoped<IUnitOfWork, UnitOfWork>()
                .AddOutbox(configuration)
                .AddMessagePublisher(configuration)
                .AddDomainEventHandlers(typeof(ServiceExtensions).Assembly)
                .AddIngredientRecognizer(configuration);

            services.AddOptions<HouseholdOptions>()
                .Bind(configuration.GetSection(HouseholdOptions.SectionName));

            services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
            services.AddOptions<JwtOptions>()
                .Bind(configuration.GetSection(JwtOptions.SectionName))
                .ValidateOnStart();

            services.AddSingleton<IValidateOptions<GoogleAuthenticationOptions>, GoogleAuthenticationOptionsValidator>();
            services.AddOptions<GoogleAuthenticationOptions>()
                .Bind(configuration.GetSection(GoogleAuthenticationOptions.SectionName))
                .ValidateOnStart();

            services.AddHealthChecks()
                .AddDbContextCheck<HappymealDbContext>();

            return services;
        }

        private IServiceCollection AddOutbox(IConfiguration configuration)
        {
            services.AddOptions<OutboxOptions>()
                .Bind(configuration.GetSection(OutboxOptions.SectionName))
                .ValidateDataAnnotations()
                .ValidateOnStart();

            services.AddScoped<OutboxDelivery>();
            services.AddHostedService<OutboxDispatcher>();

            return services;
        }
    }
}
