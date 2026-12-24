namespace IndoWildHike.Core;

public enum Language : byte { Indonesian, English }

/// <summary>Text authored in both shipped languages, so a missing translation is a compile or validation error, not a runtime fallback.</summary>
public sealed record Text(string Id, string En)
{
    public string In(Language language) => language == Language.Indonesian ? Id : En;
    public static implicit operator Text((string Id, string En) pair) => new(pair.Id, pair.En);
}
