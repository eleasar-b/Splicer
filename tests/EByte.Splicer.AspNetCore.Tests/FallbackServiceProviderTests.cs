using EByte.Splicer.AspNetCore.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace EByte.Splicer.AspNetCore.Tests;

/// <summary>Tests which container a plug-in request's services come from.</summary>
public sealed class FallbackServiceProviderTests
{
    /// <summary>A plug-in that only calls AddOptions does not hide the application's ASP.NET Core options.</summary>
    [Fact]
    public void Unconfigured_options_come_from_the_host()
    {
        using var hostServiceProvider = new ServiceCollection().Configure<JsonOptions>(o => o.SerializerOptions.MaxDepth = 7).BuildServiceProvider();
        using var pluginServiceProvider = new ServiceCollection().AddOptions().BuildServiceProvider();

        var options = new FallbackServiceProvider(pluginServiceProvider, hostServiceProvider).GetRequiredService<IOptions<JsonOptions>>();

        Assert.Equal(7, options.Value.SerializerOptions.MaxDepth);
    }

    /// <summary>Options the plug-in configures itself are the plug-in's.</summary>
    [Fact]
    public void Options_the_plugin_configures_come_from_the_plugin()
    {
        using var hostServiceProvider = new ServiceCollection().Configure<JsonOptions>(o => o.SerializerOptions.MaxDepth = 7).BuildServiceProvider();
        using var pluginServiceProvider = new ServiceCollection().Configure<JsonOptions>(o => o.SerializerOptions.MaxDepth = 3).BuildServiceProvider();

        var options = new FallbackServiceProvider(pluginServiceProvider, hostServiceProvider).GetRequiredService<IOptions<JsonOptions>>();

        Assert.Equal(3, options.Value.SerializerOptions.MaxDepth);
    }

    /// <summary>An ASP.NET Core service the plug-in registers itself wins over the host's.</summary>
    [Fact]
    public void Plugin_registrations_of_framework_types_win()
    {
        var ownPassThroughAuthorizationHandler = new PassThroughAuthorizationHandler();
        using var hostServiceProvider = new ServiceCollection().AddSingleton<IAuthorizationHandler>(new PassThroughAuthorizationHandler()).BuildServiceProvider();
        using var pluginServiceProvider = new ServiceCollection().AddSingleton<IAuthorizationHandler>(ownPassThroughAuthorizationHandler).BuildServiceProvider();

        var fallbackServiceProvider = new FallbackServiceProvider(pluginServiceProvider, hostServiceProvider);

        Assert.Same(ownPassThroughAuthorizationHandler, fallbackServiceProvider.GetRequiredService<IAuthorizationHandler>());
        Assert.Same(ownPassThroughAuthorizationHandler, Assert.Single(fallbackServiceProvider.GetServices<IAuthorizationHandler>()));
    }

    /// <summary>What the plug-in does not register comes from the host.</summary>
    [Fact]
    public void Missing_services_come_from_the_host()
    {
        var hostsPassThroughAuthorizationHandler = new PassThroughAuthorizationHandler();
        using var hostServiceProvider = new ServiceCollection().AddSingleton<IAuthorizationHandler>(hostsPassThroughAuthorizationHandler).BuildServiceProvider();
        using var pluginServiceProvider = new ServiceCollection().BuildServiceProvider();

        Assert.Same(hostsPassThroughAuthorizationHandler, new FallbackServiceProvider(pluginServiceProvider, hostServiceProvider).GetRequiredService<IAuthorizationHandler>());
    }
}
