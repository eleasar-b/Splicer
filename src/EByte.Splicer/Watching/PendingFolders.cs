using EByte.Splicer.Loading;

namespace EByte.Splicer.Watching;

/// <summary>
/// The plug-in folders <see cref="PluginWatcher"/> has seen change, each with the time it is due:
/// a folder is due once it has been quiet for the watcher's delay. Not thread-safe; the watcher holds
/// its lock around every call.
/// </summary>
/// <param name="delay">How long a folder must be quiet.</param>
/// <param name="arm">Sets the watcher's timer to fire after the given time.</param>
internal sealed class PendingFolders(TimeSpan delay, Action<TimeSpan> arm)
{
    private readonly Dictionary<string, DateTime> _due = new(PluginPaths.Comparer);
    private readonly HashSet<string> _onlyIfChanged = new(PluginPaths.Comparer);

    /// <summary>Adds folders, or moves their due time back if they are already waiting.</summary>
    /// <param name="folders">The folders.</param>
    /// <param name="onlyIfChanged">
    /// True for a rescan: the folder is reloaded only if its files changed. A real change event for
    /// the same folder overrides that.
    /// </param>
    public void Add(IEnumerable<string> folders, bool onlyIfChanged)
    {
        var due = DateTime.UtcNow + delay;
        foreach (var folder in folders)
        {
            if (!onlyIfChanged)
            {
                _onlyIfChanged.Remove(folder);
            }
            else if (!_due.ContainsKey(folder))
            {
                _onlyIfChanged.Add(folder);
            }

            _due[folder] = due;
        }

        Arm();
    }

    /// <summary>Removes and returns the folders that are due.</summary>
    /// <returns>The due folders, and those among them that are reloaded only if their files changed.</returns>
    public (string[] Folders, HashSet<string> OnlyIfChanged) TakeDue()
    {
        var now = DateTime.UtcNow;
        string[] folders = [.. _due.Where(p => p.Value <= now).Select(p => p.Key)];
        var onlyIfChanged = folders.Where(_onlyIfChanged.Remove).ToHashSet(PluginPaths.Comparer);
        foreach (var folder in folders)
        {
            _due.Remove(folder);
        }

        Arm();
        return (folders, onlyIfChanged);
    }

    private void Arm()
    {
        if (_due.Count > 0)
        {
            var wait = _due.Values.Min() - DateTime.UtcNow;
            arm(wait > TimeSpan.Zero ? wait : TimeSpan.Zero);
        }
    }
}
