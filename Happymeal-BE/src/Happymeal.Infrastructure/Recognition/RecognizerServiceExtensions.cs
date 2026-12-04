using Happymeal.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Refit;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Happymeal.Infrastructure.Recognition;

internal static class RecognizerServiceExtensions
{
    public const string HttpClientName = "recognizer";
    public const string BaseUrlKey = "Recognizer:BaseUrl";

    /// <summary>The name and port of the service in Compose.</summary>
    public const string DefaultBaseUrl = "http://recognizer:8080";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddIngredientRecognizer(IConfiguration configuration)
        {
            var settings = new RefitSettings(new SystemTextJsonContentSerializer(
                new JsonSerializerOptions(JsonSerializerDefaults.Web)
                {
                    // The generated Refit client does not build JSON metadata on its own.
                    TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
                    // A quantity sent as text is not what the contract says.
                    NumberHandling = JsonNumberHandling.Strict
                }));

            services.AddSingleton(_ => RecognizerAddress.From(configuration[BaseUrlKey]));
            services
                .AddRefitGeneratedClient<IRecognizerApi>(settings, HttpClientName)
                .ConfigureHttpClient((provider, client) =>
                    client.BaseAddress = provider.GetRequiredService<RecognizerAddress>().BaseAddress);

            services.AddScoped<IIngredientRecognizer, IngredientRecognizer>();

            return services;
        }
    }
}
