using System.Diagnostics;

namespace Splicer;

/// <summary>
/// Watches a plug-in root folder and keeps the host in sync with it: when files in a plug-in's
/// folder change, the plug-in and everything that depends on it are reloaded; a new folder is
/// loaded, a removed folder is unloaded. Changes are collected until the folder has been quiet for
/// <see cref="Delay"/>, so copying several files causes one reload.
/// </summary>
/// <remarks>
/// <see cref="PluginHost.Reload"/> checks the new files before it unloads anything, so a broken or
/// incompatible file leaves the running version in place. Events are raised on a thread-pool thread.
/// </remarks>
public sealed class PluginWatcher : IDisposable
{
    private const int MaxAttempts = 3;
    private static readonly string[] s_relevantExtensions = [".dll", ".pdb", ".json"];

    private readonly PluginHost _host;
    private readonly string _root;
    private readonly FileSystemWatcher _watcher;
    private readonly Timer _timer;
    private readonly Lock _pendingGate = new();
    private readonly Lock _processGate = new();
    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _attempts = new(StringComparer.Ordinal);
    private bool _disposed;

    /// <summary>Starts watching <paramref name="rootDirectory"/>.</summary>
    /// <param name="host">The host to keep in sync.</param>
    /// <param name="rootDirectory">The folder that contains one subfolder per plug-in.</param>
    /// <param name="delay">How long a folder must be quiet before it is reloaded. Defaults to 500 ms.</param>
    public PluginWatcher(PluginHost host, string rootDirectory, TimeSpan? delay = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
        _root = Path.GetFullPath(rootDirectory);
        Delay = delay ?? TimeSpan.FromMilliseconds(500);
        _timer = new Timer(_ => Process());
        _watcher = new FileSystemWatcher(_root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        };
        _watcher.Changed += (_, e) => OnChanged(e.FullPath);
        _watcher.Created += (_, e) => OnChanged(e.FullPath);
        _watcher.Deleted += (_, e) => OnChanged(e.FullPath);
        _watcher.Renamed += (_, e) =>
        {
            OnChanged(e.OldFullPath);
            OnChanged(e.FullPath);
        };
        _watcher.Error += (_, _) => OnOverflow();
        _watcher.EnableRaisingEvents = true;
    }

    /// <summary>Raised after a changed plug-in folder has been reloaded, loaded or unloaded.</summary>
    public event EventHandler<PluginReloadedEventArgs>? Reloaded;

    /// <summary>
    /// Raised when a changed plug-in folder still cannot be loaded after several attempts, e.g.
    /// because a DLL is broken or built against an incompatible contract.
    /// </summary>
    public event EventHandler<PluginReloadFailedEventArgs>? ReloadFailed;

    /// <summary>Gets how long a folder must be quiet before it is reloaded.</summary>
    public TimeSpan Delay { get; }

    /// <summary>Stops watching. A reload that is running is finished first.</summary>
    public void Dispose()
    {
        lock (_pendingGate)
        {
            _disposed = true;
        }

        _watcher.Dispose();
        _timer.Dispose();
        lock (_processGate)
        {
            // Waits for a running reload.
        }
    }

    private void OnChanged(string path)
    {
        var relative = Path.GetRelativePath(_root, path);
        var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (relative.StartsWith("..", StringComparison.Ordinal)
            || parts.Length > 2
            || (parts.Length == 2 && !s_relevantExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)))
        {
            return; // files in the root itself have one part and are skipped below
        }

        if (parts.Length == 1 && File.Exists(path))
        {
            return;
        }

        Schedule([Path.Combine(_root, parts[0])]);
    }

    private void OnOverflow() => Schedule(Directory.EnumerateDirectories(_root).Concat(_host.Plugins.Select(p => p.Directory)));

    private void Schedule(IEnumerable<string> folders)
    {
        lock (_pendingGate)
        {
            if (_disposed)
            {
                return;
            }

            _pending.UnionWith(folders);
            _timer.Change(Delay, Timeout.InfiniteTimeSpan);
        }
    }

    private void Process()
    {
        lock (_processGate)
        {
            string[] folders;
            lock (_pendingGate)
            {
                if (_disposed)
                {
                    return;
                }

                folders = [.. _pending];
                _pending.Clear();
            }

            var handled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var folder in folders)
            {
                Apply(folder, handled);
            }
        }
    }

    private void Apply(string folder, HashSet<string> handled)
    {
        var current = _host.Plugins.FirstOrDefault(p => string.Equals(p.Directory, folder, StringComparison.Ordinal));
        if (current is not null && handled.Contains(current.Id))
        {
            return; // already reloaded as a dependent of another changed plug-in
        }

        var hasAssemblies = Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.dll").Any();
        try
        {
            PluginReloadedEventArgs args;
            if (current is null && !hasAssemblies)
            {
                return;
            }
            else if (current is null)
            {
                args = new PluginReloadedEventArgs(folder, null, [_host.Load(folder)]);
            }
            else if (!hasAssemblies)
            {
                args = new PluginReloadedEventArgs(folder, _host.Unload(current.Id), []);
            }
            else
            {
                var result = _host.Reload(current.Id);
                args = new PluginReloadedEventArgs(folder, result.Unloaded, result.Loaded);
            }

            _attempts.Remove(folder);
            handled.UnionWith(args.Loaded.Select(p => p.Id));
            handled.UnionWith(args.Unloaded?.UnloadedPlugins ?? []);
            Raise(Reloaded, args);
        }
        catch (Exception ex) when (ex is PluginException or IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            // Files may still be being copied; try again before giving up.
            var attempts = _attempts.GetValueOrDefault(folder) + 1;
            if (attempts < MaxAttempts)
            {
                _attempts[folder] = attempts;
                Schedule([folder]);
                return;
            }

            _attempts.Remove(folder);
            Raise(ReloadFailed, new PluginReloadFailedEventArgs(folder, ex));
        }
    }

    private void Raise<TArgs>(EventHandler<TArgs>? handler, TArgs args)
    {
        try
        {
            handler?.Invoke(this, args);
        }
        catch (Exception ex)
        {
            // An exception on the timer thread would end the process.
            Trace.TraceError($"Splicer: a PluginWatcher event handler failed: {ex}");
        }
    }
}
