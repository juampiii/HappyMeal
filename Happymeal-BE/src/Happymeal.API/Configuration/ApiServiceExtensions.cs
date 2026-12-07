using Happymeal.API.Authorization;
using Happymeal.API.Middleware;
using Happymeal.API.Services;
using Happymeal.API.Mappers;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Common.Results;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;

namespace Happymeal.API.Configuration;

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
            services.AddOpenApi();
            services.AddHttpContextAccessor();
            services.AddScoped<ICurrentUser, HttpCurrentUser>();
            services.AddScoped<ICurrentHousehold, HttpCurrentHousehold>();

            services.AddSingleton<IConfigureOptions<JwtBearerOptions>, ConfigureJwtBearerOptions>();
            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

            var householdMemberPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new HouseholdMemberRequirement())
                .Build();
            services.AddAuthorizationBuilder()
                .AddPolicy(HouseholdMemberRequirement.PolicyName, householdMemberPolicy)
                .SetFallbackPolicy(householdMemberPolicy);
            services.AddScoped<IAuthorizationHandler, HouseholdMemberAuthorizationHandler>();
            services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemDetailsAuthorizationResultHandler>();

            return services;
        }
    }

    extension(WebApplication app)
    {
        public WebApplication UseApiServices()
        {
            // First, so that what the exception handler logs has the correlation id too.
            app.UseMiddleware<CorrelationLogScopeMiddleware>();
            app.UseExceptionHandler();
            app.UseStatusCodePages();

            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi().AllowAnonymous();
                app.MapScalarApiReference().AllowAnonymous();
            }
            else
            {
                app.UseHttpsRedirection();
            }

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapHealthChecks("/health").AllowAnonymous();
            app.MapControllers();

            return app;
        }
    }
}
