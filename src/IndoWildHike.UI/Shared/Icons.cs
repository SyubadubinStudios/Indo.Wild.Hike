namespace IndoWildHike.UI.Shared;

/// <summary>One solid 24-unit glyph per idea, drawn to stay legible at 14 pixels.</summary>
internal static class Icons
{
    private static readonly Dictionary<string, string> Paths = new()
    {
        ["health"] = "M12 21C5 16 2 12.5 2 8.5A5 5 0 0 1 12 6a5 5 0 0 1 10 2.5C22 12.5 19 16 12 21Z",
        ["food"] = "M2 12h20a10 8.5 0 0 1-6 8v1.5H8V20a10 8.5 0 0 1-6-8Zm3-2a7 6 0 0 1 14 0Z",
        ["water"] = "M12 2c4.5 5.5 7 9 7 12.5a7 7 0 0 1-14 0C5 11 7.5 7.5 12 2Z",
        ["rest"] = "M20.5 14.5A9 9 0 1 1 9.5 3.5a7.5 7.5 0 0 0 11 11Z",
        ["warmth"] = "M12 2c1 4 6 6.5 6 12a6 6 0 0 1-12 0c0-2.5 1-4 2.5-5.5.3 1.7 1 2.5 2 3C10.2 8 10.5 5 12 2Z",
        ["spirit"] = "M12 5C6.5 5 3 9.5 1.5 12 3 14.5 6.5 19 12 19s9-4.5 10.5-7C21 9.5 17.5 5 12 5Zm0 11a4 4 0 1 1 0-8 4 4 0 0 1 0 8Zm0-2.5a1.5 1.5 0 1 0 0-3 1.5 1.5 0 0 0 0 3Z",
        ["tent"] = "M12 3 1.5 21h7L12 13l3.5 8h7Z",
        ["village"] = "M12 3 2 11h3v10h5v-6h4v6h5V11h3Z",
        ["falls"] = "M5 3h3v18H5Zm5.5 3h3v15h-3ZM16 3h3v18h-3Z",
        ["summit"] = "M12 3 1 21h22Zm0 5 3 5-1.5 1.5L12 13l-1.5 1.5L9 13Z",
        ["place"] = "M12 2a7 7 0 0 1 7 7c0 5-7 13-7 13S5 14 5 9a7 7 0 0 1 7-7Zm0 9.5a2.5 2.5 0 1 0 0-5 2.5 2.5 0 0 0 0 5Z",
        ["shrine"] = "M4 21V9l8-6 8 6v12h-5v-7H9v7Z",
        ["bridge"] = "M1 9h22v3H1Zm2 4h2v7H3Zm16 0h2v7h-2ZM7 13c3 3 7 3 10 0v2c-3 3-7 3-10 0Z",
        ["cave"] = "M2 21C2 10 6 4 12 4s10 6 10 17h-5c0-6-1-10-5-10s-5 4-5 10Z",
        ["rain"] = "M7 13a5 5 0 0 1 .500-9.95A6 6 0 0 1 19 5.5 4 4 0 0 1 18 13ZM7 15h2l-2 6H5Zm5 0h2l-2 6h-2Zm5 0h2l-2 6h-2Z",
        ["weight"] = "M9.5 7a3.5 3.5 0 1 1 5 0H19l3 14H2L5 7Zm2.5-1a1.3 1.3 0 1 0 0-2.6A1.3 1.3 0 0 0 12 6Z",
    };

    public static string Path(string name) => Paths.GetValueOrDefault(name, Paths["place"]);

    public static string ForPlace(string kind) => kind switch
    {
        "village" or "post" => "village", "camp" => "tent", "falls" or "waterfall" => "falls", "summit" => "summit", "shrine" or "ruins" => "shrine", "bridge" => "bridge", "cave" => "cave", _ => "place",
    };
}
