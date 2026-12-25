using Notes.Features.KillSwitch;

namespace Notes.Features.Operations.Switching;

/// <summary>
/// Whether storage operations are switched on (docs/development/storage-operations.md, Switching them off): on unless an admin switched them
/// off, or shut the site down. Kept in a marker file, so that a restart doesn't switch them on again. <see cref="StorageOperations"/> stops
/// what runs, and starts nothing while they are off.
/// </summary>
public sealed class StorageOperationsSwitch
{
    private readonly KillSwitchService _killSwitch;
    private readonly TimeProvider _time;
    private readonly ILogger<StorageOperationsSwitch> _logger;
    private readonly Lock _switching = new();
    private volatile bool _isOff;

    public StorageOperationsSwitch(Config config, IWebHostEnvironment environment, KillSwitchService killSwitch, TimeProvider time,
        ILogger<StorageOperationsSwitch> logger)
    {
        _killSwitch = killSwitch;
        _time = time;
        _logger = logger;
        // Next to the marker of the kill switch
        MarkerPath = config.StorageOperationsOffMarker ?? Path.Combine(config.KeysDir ?? environment.ContentRootPath, "storage-operations-off");
        _isOff = File.Exists(MarkerPath);
        if (_isOff)
            _logger.LogWarning("Storage operations are switched off ({marker} exists): none is started until an admin switches them on", MarkerPath);
        _killSwitch.Engaged += () => SwitchedOff?.Invoke();
    }

    /// <summary>The file whose existence keeps them switched off.</summary>
    public string MarkerPath { get; }

    public bool IsOn => !_isOff && !_killSwitch.IsEngaged;

    /// <summary>They are off from now on (<see cref="IsOn"/> says so already).</summary>
    public event Action? SwitchedOff;

    /// <summary>They are on again (<see cref="IsOn"/> says so already).</summary>
    public event Action? SwitchedOn;

    /// <summary>
    /// Switches them on or off, at once. Whether that could be saved: if not, it holds only until the app restarts (which the log says).
    /// </summary>
    public bool Set(bool on, string adminName)
    {
        // (One after the other, so that the marker says what the last one asked for)
        lock (_switching)
        {
            bool changes = _isOff == on;
            _isOff = !on;
            if (changes)
            {
                _logger.LogWarning("Storage operations were switched {state} by {admin}", on ? "on" : "off", adminName);
                (on ? SwitchedOn : SwitchedOff)?.Invoke();
            }

            // (Also where nothing changes: it may not have been saved the last time)
            try
            {
                if (on)
                    File.Delete(MarkerPath);
                else
                    File.WriteAllText(MarkerPath, $"Storage operations switched off by {adminName} at {_time.GetUtcNow():o}\n");
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _logger.LogError(e, "Could not save that storage operations are switched {state} in {marker}: undone by the next restart",
                    on ? "on" : "off", MarkerPath);
                return false;
            }
        }
    }
}
