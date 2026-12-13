using System;
using System.Collections.Generic;
using System.Linq;

for (int seed = 0; seed < 100; seed++)
{
    foreach (int batch in new[] { 1, 6, 13, 199, 200 })
    {
        var deck = new GlassBridgeQuestionDeck(200, seed);
        var same = new GlassBridgeQuestionDeck(200, seed);
        var cycle = new HashSet<int>();
        for (int attempt = 0; attempt < 100; attempt++)
        {
            var drawn = deck.Draw(batch);
            if (!drawn.SequenceEqual(same.Draw(batch)) || drawn.Distinct().Count() != batch)
                throw new Exception("Invalid or nondeterministic batch");
            foreach (int item in drawn)
            {
                if (cycle.Count == 200) cycle.Clear();
                if (item < 0 || item >= 200 || !cycle.Add(item))
                    throw new Exception("Repeated question before exhausting bank");
            }
        }
    }
}
Console.WriteLine("PASS: deterministic batches, valid indices, no repeats before all 200 questions (100 seeds, 5 batch sizes).");
