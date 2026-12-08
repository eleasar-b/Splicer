global using Xunit;
using System.Reflection;

namespace Splicer.Tests;

[AttributeUsage(AttributeTargets.Assembly)]
public sealed class PluginOutputAttribute(string path) : Attribute
{
    public string Path { get; } = path;
}

/// <summary>Kopiert die gebauten Beispiel-Plug-ins in einen eigenen temporären Ordner pro Test.</summary>
public sealed class PluginSandbox : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("splicer-tests-").FullName;

    public PluginSandbox(params string[] plugins)
    {
        var source = typeof(PluginSandbox).Assembly.GetCustomAttribute<PluginOutputAttribute>()!.Path;
        foreach (var plugin in plugins)
        {
            var from = Path.Combine(source, plugin);
            var to = Path.Combine(Root, plugin);
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from))
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }
    }

    public string this[string plugin] => Path.Combine(Root, plugin);

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); } catch (IOException) { }
    }
}
