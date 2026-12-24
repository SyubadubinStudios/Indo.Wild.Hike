namespace IndoWildHike.Gameplay;

/// <summary>What is in the pack. Weight matters: it feeds straight into speed and stamina.</summary>
public sealed class Inventory(IReadOnlyDictionary<string, ItemDefinition> definitions, Dictionary<string, int> contents)
{
    public const float Capacity = 18;

    public IReadOnlyDictionary<string, int> Contents => contents;
    public float Weight => contents.Sum(c => definitions[c.Key].Kg * c.Value);

    public int Count(string item) => contents.GetValueOrDefault(item);
    public bool Has(string item, int count = 1) => Count(item) >= count;
    public bool Has(IReadOnlyDictionary<string, int> needs) => needs.All(n => Has(n.Key, n.Value));

    public void Add(string item, int count = 1)
    {
        if (!definitions.ContainsKey(item)) throw new ArgumentException($"Unknown item '{item}'.");
        contents[item] = Count(item) + count;
    }

    public bool Remove(string item, int count = 1)
    {
        var left = Count(item) - count;
        if (left < 0) return false;
        if (left == 0) contents.Remove(item);
        else contents[item] = left;
        return true;
    }

    public bool Remove(IReadOnlyDictionary<string, int> needs)
    {
        if (!Has(needs)) return false;
        foreach (var (item, count) in needs) Remove(item, count);
        return true;
    }
}
