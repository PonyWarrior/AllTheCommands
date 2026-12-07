namespace DualMod.AllTheCommands.Client.Foulborn;

/// <summary>
/// The slash commands pasted with item codes (/set_level, /gem, /add_passive...), sent to the chat one at a time. While
/// their items are being made (or wait for room) they are held, since a command that makes an item needs room too; a
/// hold lasts at most <see cref="HoldLimit"/> seconds, after which the commands are dropped rather than run long after
/// the paste, whenever some later Import happens to finish.
/// </summary>
public sealed class PastedCommands
{
    /// <summary>The longest commands wait for their items, in seconds.</summary>
    public const float HoldLimit = 300f;

    /// <summary>The time between two commands, in seconds.</summary>
    public const float Gap = 0.35f;

    private readonly Queue<string> _queue = new();
    private float _gap, _heldFor;

    /// <summary>Waiting for their items.</summary>
    public bool Held { get; private set; }

    public int Count => _queue.Count;

    /// <summary>Adds confirmed commands; with <paramref name="waitForItems"/> they (and any still queued) wait for the
    /// pasted items. A paste of commands alone never releases commands that wait.</summary>
    public void Add(IEnumerable<string> commands, bool waitForItems)
    {
        ArgumentNullException.ThrowIfNull(commands);
        foreach (string command in commands) _queue.Enqueue(command);
        if (waitForItems && _queue.Count > 0)
        {
            Held = true;
            _heldFor = 0f;
        }
        _gap = 0f;
    }

    /// <summary>Every pasted item is made: the commands go.</summary>
    public void ItemsDone() => Held = false;

    /// <summary>Advances the time: the command to send now, or null. <paramref name="dropped"/>: how many commands were
    /// dropped because their items were not made within <see cref="HoldLimit"/>.</summary>
    public string? Next(float deltaSeconds, out int dropped)
    {
        dropped = 0;
        if (_queue.Count == 0)
        {
            Held = false;
            return null;
        }
        if (Held)
        {
            if ((_heldFor += deltaSeconds) < HoldLimit) return null;
            dropped = _queue.Count;
            _queue.Clear();
            Held = false;
            return null;
        }
        if ((_gap -= deltaSeconds) > 0f) return null;
        _gap = Gap;
        return _queue.Dequeue();
    }
}
