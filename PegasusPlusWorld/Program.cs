using Microsoft.AspNetCore.StaticFiles;
using System.Net;
var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorPages();
builder.Services.AddControllersWithViews();

builder.Services.AddControllersWithViews();

builder.Services.AddHttpClient("PemsClient", (sp, client) =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var baseUrl = config["PemsApi:BaseUrl"]
        ?? throw new InvalidOperationException("PemsApi:BaseUrl is missing in appsettings.json.");
    var apiKey = config["PemsApi:ApiKey"]
        ?? throw new InvalidOperationException("PemsApi:ApiKey is missing in appsettings.json.");

    client.BaseAddress = new Uri(baseUrl);
    client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
    client.Timeout = TimeSpan.FromSeconds(60);
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
{
    AutomaticDecompression = DecompressionMethods.All,
    MaxConnectionsPerServer = 32,
    PooledConnectionLifetime = TimeSpan.FromMinutes(5)
});



var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

// Serve .glb 3D models from wwwroot/models/
var provider = new FileExtensionContentTypeProvider();
provider.Mappings[".glb"] = "model/gltf-binary";
app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = provider
});

// Show ComingSoon page on 404 errors
app.Use(async (context, next) =>
{
    await next();

    if (context.Response.StatusCode == 404 &&
        !context.Response.HasStarted &&
        !context.Request.Path.StartsWithSegments("/ComingSoon"))
    {
        context.SetEndpoint(null);
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = "/ComingSoon";
        await next();
    }
});

app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
