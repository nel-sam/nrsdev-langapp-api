namespace Routes;

internal sealed record Config(bool enableAuth);

public static class ConfigRoutes
{
    public static void MapConfigRoutes(this IEndpointRouteBuilder app)
    {
     app.MapGet("/config", async () =>
     {
         return new Config
         (
            enableAuth: false
        );
     });   
    }
}