namespace Gearnix.Api.Modules.Catalog;

public static class CatalogSetup
{
    public static IServiceCollection AddCatalogModule(this IServiceCollection services)
    {
        services.AddScoped<CategoryRepository>();
        services.AddScoped<CategoryService>();
        services.AddScoped<ProductRepository>();
        services.AddScoped<ProductService>();
        services.AddScoped<ICatalogService, CatalogService>();
        services.AddScoped<Seeding.CatalogSeeder>();
        return services;
    }
}
