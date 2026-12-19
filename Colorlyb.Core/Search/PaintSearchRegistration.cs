using Microsoft.Extensions.DependencyInjection;

namespace Colorlyb.Core.Search;

public static class PaintSearchRegistration
{
    /// <summary>
    /// Registers <see cref="IPaintSearch"/>: Meilisearch when <see cref="MeilisearchOptions.Url"/> is set, otherwise a
    /// stand-in that sends every text filter to SQL. Needs a scoped IDbConnection and a TimeProvider.
    /// </summary>
    public static IServiceCollection AddPaintSearch(this IServiceCollection services, MeilisearchOptions options)
    {
        if (!options.IsConfigured)
            return services.AddSingleton<IPaintSearch, NoPaintSearch>();

        services.AddSingleton(options);
        services.AddSingleton<MeilisearchState>();
        return services.AddScoped<IPaintSearch, MeilisearchPaintSearch>();
    }
}
