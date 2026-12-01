namespace VllmChat.Web.Services;

public static class VLLMResilienceHandlerExtensions
{
    // Self-hosted models can take minutes to answer, especially on CPU or right after a cold start.
    // Extend the default HTTP timeouts for every HttpClient in this app.
    public static IServiceCollection AddVLLMResilienceHandler(this IServiceCollection services)
    {
        services.ConfigureHttpClientDefaults(http =>
        {
#pragma warning disable EXTEXP0001 // RemoveAllResilienceHandlers is experimental
            http.RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001

            http.AddStandardResilienceHandler(config =>
            {
                config.AttemptTimeout.Timeout = TimeSpan.FromMinutes(5);

                // Must be at least double the AttemptTimeout to pass options validation
                config.CircuitBreaker.SamplingDuration = TimeSpan.FromMinutes(10);
                config.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(10);
            });

            http.AddServiceDiscovery();
        });

        return services;
    }
}
