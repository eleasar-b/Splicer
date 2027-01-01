using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.AspNetCore.Tests.Support;

/// <summary>An ASP.NET Core application on a test server with Splicer and plug-in controllers.</summary>
internal sealed class WebTestHost : IAsyncDisposable
{
    /// <summary>The time a test waits for plug-ins to be collected.</summary>
    public static readonly TimeSpan CollectionTimeout = TimeSpan.FromSeconds(10);

    private readonly WebApplication _webApplication;

    private WebTestHost(WebApplication webApplication)
    {
        _webApplication = webApplication;
        Plugins = webApplication.Services.GetRequiredService<PluginHost>();
        Client = webApplication.GetTestClient();
    }

    /// <summary>Gets the application's plug-in host.</summary>
    public PluginHost Plugins { get; }

    /// <summary>Gets the application's service provider.</summary>
    public IServiceProvider Services => _webApplication.Services;

    /// <summary>Gets a client that sends requests to the test server.</summary>
    public HttpClient Client { get; }

    /// <summary>Builds and starts an application.</summary>
    /// <param name="configureOptions">Optional configuration of the endpoint options.</param>
    /// <param name="configureEndpoints">Optional conventions for all plug-in controllers.</param>
    /// <param name="beforeMap">Runs after the application is built, before the plug-in controllers are mapped.</param>
    /// <returns>The started application.</returns>
    public static async Task<WebTestHost> StartAsync(
        Action<PluginControllerOptions>? configureOptions = null,
        Action<IEndpointConventionBuilder>? configureEndpoints = null,
        Action<PluginHost>? beforeMap = null)
    {
        var webApplicationBuilder = WebApplication.CreateBuilder();
        webApplicationBuilder.WebHost.UseTestServer();
        webApplicationBuilder.Services.AddSplicer(o => o.SharedAssemblies.Add("HostContracts")).AddPluginControllers(configureOptions);
        // The test assembly is not the entry assembly, so MVC does not find HostController by itself.
        webApplicationBuilder.Services.AddControllers().AddApplicationPart(typeof(HostController).Assembly);

        var webApplication = webApplicationBuilder.Build();
        beforeMap?.Invoke(webApplication.Services.GetRequiredService<PluginHost>());
        var endpointConventionBuilder = webApplication.MapPluginControllers();
        configureEndpoints?.Invoke(endpointConventionBuilder);
        webApplication.MapPluginStaticFiles();
        await webApplication.StartAsync();
        return new WebTestHost(webApplication);
    }

    /// <summary>Sends a GET request and returns the status code and body.</summary>
    /// <param name="path">The request path.</param>
    /// <returns>The status code and the body.</returns>
    public async Task<(int Status, string Body)> GetAsync(string path)
    {
        using var httpResponseMessage = await Client.GetAsync(new Uri(path, UriKind.Relative));
        return ((int)httpResponseMessage.StatusCode, await httpResponseMessage.Content.ReadAsStringAsync());
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _webApplication.StopAsync();
        await _webApplication.DisposeAsync();
    }
}
