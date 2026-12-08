using Happymeal.API.Configuration;
using Happymeal.Application.Configuration;
using Happymeal.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Happymeal.IntegrationTests.Infrastructure;

public static class ServiceHarness
{
    /// <summary>
    /// The services of the API on the database of <paramref name="factory"/>, without a host, so no background
    /// worker runs. <paramref name="configure"/> adds what the test needs after the registrations of the API.
    /// </summary>
    public static ServiceProvider CreateServices(
        HappymealApiFactory factory,
        Action<IServiceCollection> configure)
    {
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApiServices();
        services.AddApplicationServices();
        services.AddInfrastructure(configuration);
        configure(services);

        return services.BuildServiceProvider();
    }
}
