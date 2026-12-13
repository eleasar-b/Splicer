using System.Diagnostics;
using EByte.Splicer.Loading;
using EByte.Splicer.Metadata;
using EByte.Splicer.Watching;

namespace EByte.Splicer;

/// <summary>
/// Watches a plug-in root folder and keeps the host in sync with it: when files in a plug-in's
/// folder change, the plug-in and everything that depends on it are reloaded; a new folder is
/// loaded, a removed folder is unloaded. Changes are collected until the folder has been quiet for
/// <see cref="Delay"/>, so copying several files causes one reload.
/// </summary>
/// <remarks>
/// <see cref="PluginHost.Reload"/> checks the new files before it unloads anything, so a broken or
/// incompatible file leaves the running version in place. If the new version fails while it starts,
/// the old one is already unloaded; <see cref="ReloadFailed"/> reports it. The plug-ins that depend on it
/// are loaded again once it loads, even after a later fix. Events are raised on a thread-pool thread.
/// </remarks>
public sealed class PluginWatcher : IDisposable
{
    private const int MaxAttempts = 3;
    private static readonly TimeSpan s_maxRestartDelay = TimeSpan.FromMinutes(1);

    private readonly PluginHost _host;
    private readonly string _root;
    private readonly FileSystemWatcher _watcher;
    private readonly Timer _timer;
    private readonly Timer _restartTimer;
    private readonly FolderFingerprints _fingerprints = new();
    private readonly Lock _pendingGate = new();
    private readonly Lock _processGate = new();
    private readonly PendingFolders _pending;
    private readonly Dictionary<string, int> _attempts = new(PluginPaths.Comparer);
    private readonly Dictionary<string, string[]> _waitingDependents = new(PluginPaths.Comparer); // by failed folder
    private TimeSpan _restartDelay;
    private bool _disposed;

    /// <summary>Starts watching <paramref name="rootDirectory"/>.</summary>
    /// <param name="host">The host to keep in sync.</param>
    /// <param name="rootDirectory">The folder that contains one subfolder per plug-in.</param>
    /// <param name="delay">How long a folder must be quiet before it is reloaded. Defaults to 500 ms.</param>
    public PluginWatcher(PluginHost host, string rootDirectory, TimeSpan? delay = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
        _root = PluginPaths.Normalize(rootDirectory);
        Delay = delay ?? TimeSpan.FromMilliseconds(500);
        _timer = new Timer(_ => Process());
        _pending = new PendingFolders(Delay, wait => _timer.Change(wait, Timeout.InfiniteTimeSpan));
        _restartTimer = new Timer(_ => Recover(restart: true));
        foreach (var folder in Directory.EnumerateDirectories(_root))
        {
            _fingerprints.Remember(folder);
        }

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
        _watcher.Error += (_, e) => OnError(e.GetException());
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
        _restartTimer.Dispose();
        lock (_processGate)
        {
            // Waits for a running reload.
        }
    }

    private void OnChanged(string path)
    {
        var relative = Path.GetRelativePath(_root, path);
        var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (relative.StartsWith("..", StringComparison.Ordinal) || (parts.Length == 1 && File.Exists(path)))
        {
            return; // outside the root, or a file in the root itself
        }

        // A subfolder moved in or out is one event without an extension: compare the folder's files to decide
        var maybeFolder = parts.Length > 1 && !FolderFingerprints.IsRelevant(path);
        if (maybeFolder && Path.HasExtension(path) && !Directory.Exists(path))
        {
            return; // a data file
        }

        Schedule([Path.Combine(_root, parts[0])], onlyIfChanged: maybeFolder);
    }

    /// <summary>
    /// Events were lost (buffer overflow) or the watcher failed: restart it if needed and check every
    /// folder under the root, and every plug-in loaded from it. Only folders whose files changed are reloaded.
    /// </summary>
    /// <param name="error">The watcher's error.</param>
    internal void OnError(Exception error)
    {
        Trace.TraceWarning($"Splicer: the plug-in folder watcher reported an error; rescanning '{_root}': {error.Message}");
        Recover(restart: error is not InternalBufferOverflowException);
    }

    /// <summary>
    /// Restarts the watcher and rescans. If that fails (the root may be gone for a moment), it is
    /// reported through <see cref="ReloadFailed"/> and tried again with a growing delay, because a
    /// stopped watcher raises no more events.
    /// </summary>
    private void Recover(bool restart)
    {
        try
        {
            // Throws while the root is missing; restarting then would raise Error again, recursively
            var folders = Directory.EnumerateDirectories(_root).ToList();
            lock (_pendingGate)
            {
                if (_disposed)
                {
                    return;
                }

                if (restart)
                {
                    _watcher.EnableRaisingEvents = false;
                    _watcher.EnableRaisingEvents = true;
                }

                _restartDelay = TimeSpan.Zero;
            }

            Schedule(
                folders
                    .Concat(_host.Plugins.Select(p => p.Directory).Where(d => PluginPaths.IsInside(d, _root))),
                onlyIfChanged: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or ObjectDisposedException)
        {
            Trace.TraceError($"Splicer: the plug-in folder watcher could not restart or rescan '{_root}': {ex}");
            lock (_pendingGate)
            {
                if (_disposed)
                {
                    return;
                }

                _restartDelay = _restartDelay == TimeSpan.Zero ? TimeSpan.FromSeconds(1) : (_restartDelay * 2 < s_maxRestartDelay ? _restartDelay * 2 : s_maxRestartDelay);
                _restartTimer.Change(_restartDelay, Timeout.InfiniteTimeSpan);
            }

            Raise(ReloadFailed, new PluginReloadFailedEventArgs(_root, ex));
        }
    }

    private void Schedule(IEnumerable<string> folders, bool onlyIfChanged = false)
    {
        lock (_pendingGate)
        {
            if (_disposed)
            {
                return;
            }

            _pending.Add(folders, onlyIfChanged);
        }
    }

    private void Process()
    {
        lock (_processGate)
        {
            string[] folders;
            HashSet<string> onlyIfChanged;
            lock (_pendingGate)
            {
                if (_disposed)
                {
                    return;
                }

                (folders, onlyIfChanged) = _pending.TakeDue();
            }

            var handled = new HashSet<string>(PluginKeyFormat.Comparer);
            foreach (var folder in folders)
            {
                if (onlyIfChanged.Contains(folder) && !HasChanged(folder))
                {
                    continue;
                }

                Apply(folder, handled);
            }
        }
    }

    private void Apply(string folder, HashSet<string> handled)
    {
        var normalized = PluginPaths.Normalize(folder);
        var plugins = _host.Plugins; // before a reload unloads the dependents
        var current = plugins.FirstOrDefault(p => PluginPaths.Comparer.Equals(p.Directory, normalized));
        if (current is not null && handled.Contains(current.Key))
        {
            return; // already reloaded as a dependent of another changed plug-in
        }

        try
        {
            var hasAssemblies = Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.dll").Any();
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
                args = new PluginReloadedEventArgs(folder, _host.Unload(current.Key), []);
            }
            else
            {
                var result = _host.Reload(current.Key);
                args = new PluginReloadedEventArgs(folder, result.Unloaded, result.Loaded);
            }

            _attempts.Remove(folder);
            _fingerprints.Remember(folder);
            if (_waitingDependents.Remove(normalized, out var dependents))
            {
                var loaded = _host.Plugins.Select(p => p.Directory).ToHashSet(PluginPaths.Comparer);
                Schedule(dependents.Where(d => !loaded.Contains(d)));
            }

            handled.UnionWith(args.Loaded.Select(p => p.Key));
            handled.UnionWith(args.Unloaded?.UnloadedPlugins ?? []);
            Raise(Reloaded, args);
        }
        catch (Exception ex)
        {
            // Files may still be being copied; try again before giving up. Anything else is reported
            // right away: an exception on the timer thread would end the process.
            if (ex is PluginException { Unloaded: { } unloaded })
            {
                // Reload unloaded the dependents too; they can only load again after this folder does
                _waitingDependents[normalized] = [.. plugins.Where(p => unloaded.UnloadedPlugins.Contains(p.Key, PluginKeyFormat.Comparer)).Select(p => p.Directory)];
            }

            var transient = ex is PluginException or IOException or UnauthorizedAccessException or BadImageFormatException;
            var attempts = _attempts.GetValueOrDefault(folder) + 1;
            if (transient && attempts < MaxAttempts)
            {
                _attempts[folder] = attempts;
                Schedule([folder]);
                return;
            }

            _attempts.Remove(folder);
            Raise(ReloadFailed, new PluginReloadFailedEventArgs(folder, ex));
        }
    }

    private bool HasChanged(string folder)
    {
        try
        {
            return _fingerprints.HasChanged(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true; // let Apply retry and report it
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
