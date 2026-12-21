namespace MidiaViewer;

// The playlist and the player use the same cycle of stable indices into the filtered library.
public sealed class PlaybackOrder(Random? random = null)
{
    readonly Random rng = random ?? Random.Shared;
    List<int> cycle = [];
    List<int>? previous, following;
    readonly HashSet<int> failed = [];
    public IReadOnlyList<int> Playlist => cycle;
    public int Revision { get; private set; }
    public int Position { get; private set; } = -1;
    public int Current { get; private set; } = -1;
    public int Count { get; private set; }
    public bool Complete { get; set; }
    public bool Shuffle { get; private set; }
    public bool HasPlayable => cycle.Count > 0;

    public void Reset(bool shuffle)
    {
        Count = 0;
        Current = Position = -1;
        Complete = false;
        Shuffle = shuffle;
        cycle.Clear();
        previous = following = null;
        failed.Clear();
        Revision++;
    }

    public void Append()
    {
        int end = cycle.Count;
        cycle.Add(Count++);
        // Incremental Fisher-Yates: discoveries can only change the unplayed suffix.
        if (Shuffle) Swap(end, rng.Next(Position + 1, end + 1));
        Revision++;
    }

    void Swap(int a, int b) => (cycle[a], cycle[b]) = (cycle[b], cycle[a]);

    void Randomize(int avoid)
    {
        for (int i = cycle.Count - 1; i > 0; i--) Swap(i, rng.Next(i + 1));
        if (cycle.Count > 1 && cycle[0] == avoid) Swap(0, rng.Next(1, cycle.Count));
    }

    public void ChangeShuffle(bool shuffle, int highlighted = -1)
    {
        Shuffle = shuffle;
        previous = following = null;
        if (shuffle)
        {
            // Keep the current item as the first played entry so Back still works.
            Randomize(Current >= 0 ? Current : highlighted);
            int at = cycle.IndexOf(Current);
            if (at >= 0)
            {
                Swap(0, at);
                Position = 0;
                if (cycle.Count > 2 && cycle[1] == highlighted) Swap(1, rng.Next(2, cycle.Count));
            }
            else Position = -1;
        }
        else
        {
            cycle.Sort();
            Position = cycle.IndexOf(Current);
        }
        Revision++;
    }

    public int Select(int id)
    {
        if (id < 0 || id >= Count) return -1;
        if (failed.Remove(id))
        {
            if (Shuffle) cycle.Add(id);
            else cycle.Insert(~cycle.BinarySearch(id), id);
            Revision++;
        }
        int at = cycle.IndexOf(id);
        // A gallery choice starts playback at the chosen item without discarding the unseen ones.
        if (Shuffle && at > Position + 1)
        {
            cycle.RemoveAt(at);
            at = Position + 1;
            cycle.Insert(at, id);
            Revision++;
        }
        return GoTo(at);
    }

    public int GoTo(int position)
    {
        if (position < 0 || position >= cycle.Count) return -1;
        Position = position;
        return Current = cycle[position];
    }

    public void MarkFailed()
    {
        if (Current < 0 || !failed.Add(Current)) return;
        cycle.RemoveAt(Position--);
        previous?.Remove(Current);
        following?.Remove(Current);
        Revision++;
    }

    // At most two adjacent shuffle cycles are retained for seamless Back/Next at a boundary.
    public int Move(int direction)
    {
        if (!HasPlayable) return -1;
        int next = Position + direction;
        if (next >= 0 && next < cycle.Count) return GoTo(next);
        if (direction > 0 && !Complete) return -1;
        if (!Shuffle) return GoTo(direction > 0 ? 0 : cycle.Count - 1);
        if (direction < 0)
        {
            if (previous is not { Count: > 0 }) return -1;
            following = cycle;
            cycle = previous;
            previous = null;
            Revision++;
            return GoTo(cycle.Count - 1);
        }
        previous = cycle;
        if (following != null)
        {
            cycle = following;
            following = null;
        }
        else
        {
            cycle = new List<int>(cycle);
            Randomize(Current);
        }
        Revision++;
        return GoTo(0);
    }
}
