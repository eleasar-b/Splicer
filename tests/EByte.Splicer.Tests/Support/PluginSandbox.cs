using System.Reflection;

namespace EByte.Splicer.Tests.Support;

/// <summary>Copies the built sample plug-ins into a separate temporary folder per test.</summary>
internal sealed class PluginSandbox : IDisposable
{
    /// <summary>Initializes a sandbox with copies of the given sample plug-ins.</summary>
    /// <param name="plugins">Names of the sample plug-ins to copy.</param>
    public PluginSandbox(params string[] plugins)
    {
        var source = typeof(PluginSandbox).Assembly.GetCustomAttribute<PluginOutputAttribute>()!.Path;
        foreach (var plugin in plugins)
        {
            var from = Path.Combine(source, plugin);
            var to = Path.Combine(Root, plugin);
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(to, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
        }
    }

    /// <summary>Gets the folder that contains one subfolder per plug-in.</summary>
    public string Root { get; } = Directory.CreateTempSubdirectory("splicer-tests-").FullName;

    /// <summary>Gets the folder of one plug-in.</summary>
    /// <param name="plugin">The plug-in name.</param>
    public string this[string plugin] => Path.Combine(Root, plugin);

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // Best effort; the OS cleans up temp folders eventually.
        }
    }
}
