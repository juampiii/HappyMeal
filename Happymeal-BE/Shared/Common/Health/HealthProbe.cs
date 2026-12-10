namespace Happymeal.Common.Health;

/// <summary>
/// Lets a service image check its own health without shell tools: the container runs its
/// assembly with <see cref="Argument"/>, which asks the running service for /health and exits.
/// </summary>
public static class HealthProbe
{
    public const string Argument = "--health-probe";

    public static readonly Uri DefaultUri = new("http://127.0.0.1:8080/health");
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(3);

    public static bool IsRequested(string[] args) => args is [Argument];

    /// <summary>Returns the process exit code: 0 when /health answers 2xx, 1 otherwise.</summary>
    public static async Task<int> RunAsync(
        Uri? uri = null,
        TimeSpan? timeout = null)
    {
        var target = uri ?? DefaultUri;
        // Only a direct 2xx counts as healthy, so a redirect is reported instead of followed.
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
        using var client = new HttpClient(handler) { Timeout = timeout ?? DefaultTimeout };

        try
        {
            using var response = await client.GetAsync(target, HttpCompletionOption.ResponseHeadersRead);
            if (response.IsSuccessStatusCode)
            {
                Console.Out.WriteLine($"Healthy: {target} answered {(int)response.StatusCode}.");
                return 0;
            }

            Console.Error.WriteLine($"Unhealthy: {target} answered {(int)response.StatusCode}.");
            return 1;
        }
        catch (HttpRequestException exception)
        {
            Console.Error.WriteLine($"Unhealthy: {target} could not be reached. {exception.Message}");
            return 1;
        }
        catch (TaskCanceledException)
        {
            Console.Error.WriteLine($"Unhealthy: {target} did not answer within {client.Timeout.TotalSeconds:0.#} s.");
            return 1;
        }
    }
}
