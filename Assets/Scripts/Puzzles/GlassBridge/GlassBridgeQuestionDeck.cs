using System;
using System.Collections.Generic;

// Draws every item before starting another shuffled cycle, even across bridge retries.
public sealed class GlassBridgeQuestionDeck
{
    private readonly int size;
    private readonly Random random;
    private readonly Queue<int> bag = new Queue<int>();
    private HashSet<int> previous = new HashSet<int>();
    public GlassBridgeQuestionDeck(int count, int seed)
    { if (count < 1) throw new ArgumentOutOfRangeException(nameof(count)); size = count; random = new Random(seed); }
    private void Refill()
    {
        var items = new List<int>(); for (int i = 0; i < size; i++) items.Add(i);
        for (int i = items.Count - 1; i > 0; i--)
        { int j = random.Next(i + 1); (items[i], items[j]) = (items[j], items[i]); }
        // Put the previous attempt at the end of a new cycle when enough alternatives exist.
        foreach (int i in items) if (!previous.Contains(i)) bag.Enqueue(i);
        foreach (int i in items) if (previous.Contains(i)) bag.Enqueue(i);
    }
    public int[] Draw(int count)
    {
        if (count < 1 || count > size) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new List<int>(); var used = new HashSet<int>(); var deferred = new List<int>();
        while (result.Count < count)
        {
            if (bag.Count == 0) Refill();
            int index = bag.Dequeue();
            if (!used.Add(index)) { deferred.Add(index); continue; }
            result.Add(index);
        }
        foreach (int item in deferred) bag.Enqueue(item);
        previous = used; return result.ToArray();
    }
}
