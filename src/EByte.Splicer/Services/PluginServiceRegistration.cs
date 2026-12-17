namespace EByte.Splicer.Services;

/// <summary>A service the host gives each plug-in an instance of its own; see <see cref="SplicerOptions.AddPluginService{TService}"/>.</summary>
/// <param name="ServiceType">The service type.</param>
/// <param name="Factory">Creates the plug-in's instance from the host's services and the plug-in's identity.</param>
internal sealed record PluginServiceRegistration(Type ServiceType, Func<IServiceProvider, PluginInfo, object> Factory);
