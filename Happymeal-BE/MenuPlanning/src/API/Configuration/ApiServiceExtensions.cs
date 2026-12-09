using Happymeal.Common.Results;
using Happymeal.MenuPlanning.API.Authorization;
using Happymeal.MenuPlanning.API.Mappers;
using Happymeal.MenuPlanning.API.Services;
using Happymeal.MenuPlanning.Application.Common.Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Happymeal.MenuPlanning.API.Configuration;

public static class ApiServiceExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddApiServices()
        {
            services.AddControllers().ConfigureApiBehaviorOptions(options =>
            {
                options.InvalidModelStateResponseFactory = context => new BadRequestObjectResult(
                    ProblemDetailsMapper.MapToInvalidRequestProblemDetails(context));
            });
            services.AddProblemDetails(options =>
            {
                options.CustomizeProblemDetails = context =>
                {
                    var code = context.ProblemDetails.Status switch
                    {
                        StatusCodes.Status400BadRequest => ErrorCodes.InvalidRequest,
                        StatusCodes.Status404NotFound => ErrorCodes.NotFound,
                        StatusCodes.Status405MethodNotAllowed => ErrorCodes.MethodNotAllowed,
                        StatusCodes.Status409Conflict => ErrorCodes.Conflict,
                        StatusCodes.Status415UnsupportedMediaType => ErrorCodes.UnsupportedMediaType,
                        >= StatusCodes.Status500InternalServerError => ErrorCodes.Unexpected,
                        _ => ErrorCodes.HttpError
                    };
                    context.ProblemDetails.Extensions.TryAdd("code", code);
                };
            });
            services.AddHttpContextAccessor();
            services.AddScoped<ICurrentHousehold, HttpCurrentHousehold>();

            services.AddSingleton<IConfigureOptions<JwtBearerOptions>, ConfigureJwtBearerOptions>();
            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

            // Every route needs a valid session unless it says otherwise, like /health.
            services.AddAuthorizationBuilder()
                .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

            return services;
        }
    }

    extension(WebApplication app)
    {
        public WebApplication UseApiServices()
        {
            app.UseExceptionHandler();
            app.UseStatusCodePages();

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapHealthChecks("/health").AllowAnonymous();
            app.MapControllers();

            return app;
        }
    }
}
