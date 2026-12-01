namespace SenkifyMH.Core;

public enum RepeatMode { Off, All, One }

public sealed class PlaybackQueue
{
    private readonly List<string> source = [];
    private readonly List<string> pending = [];
    private readonly List<string> history = [];
    private readonly Queue<string> requested = new();
    private bool shuffle;
    public string? Current { get; private set; }
    public RepeatMode Repeat { get; set; }
    public bool Shuffle
    {
        get => shuffle;
        set
        {
            if (shuffle == value) return;
            shuffle = value;
            var remaining = pending.ToHashSet(StringComparer.OrdinalIgnoreCase);
            pending.Clear();
            pending.AddRange(source.Where(remaining.Contains));
            if (shuffle) Random.Shared.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(pending));
        }
    }

    public IEnumerable<string> Upcoming => requested.Concat(pending);

    public void Start(IEnumerable<string> paths, string current)
    {
        source.Clear();
        source.AddRange(paths.Distinct(StringComparer.OrdinalIgnoreCase));
        if (!source.Contains(current, StringComparer.OrdinalIgnoreCase)) source.Add(current);
        history.Clear();
        requested.Clear();
        Current = current;
        Refill(true);
    }

    private void Refill(bool initial)
    {
        pending.Clear();
        if (shuffle)
        {
            pending.AddRange(source.Where(path => !initial || path != Current));
            Random.Shared.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(pending));
            if (pending.Count > 1 && pending[0] == Current)
                (pending[0], pending[1]) = (pending[1], pending[0]);
            return;
        }

        pending.AddRange(initial ? source.Skip(source.IndexOf(Current!) + 1) : source);
    }

    public void Enqueue(string path) => requested.Enqueue(path);

    public string? Move(int direction, bool automatic)
    {
        if (Current is null) return requested.TryDequeue(out var first) ? Current = first : null;
        if (automatic && Repeat == RepeatMode.One) return Current;
        if (direction < 0)
        {
            if (history.Count == 0) return null;
            Current = history[^1];
            history.RemoveAt(history.Count - 1);
            return Current;
        }
        if (!requested.TryDequeue(out var next))
        {
            if (pending.Count == 0 && Repeat == RepeatMode.All) Refill(false);
            if (pending.Count == 0) return null;
            next = pending[0];
            pending.RemoveAt(0);
        }
        history.Add(Current);
        if (history.Count > 1000) history.RemoveAt(0);
        return Current = next;
    }
}
