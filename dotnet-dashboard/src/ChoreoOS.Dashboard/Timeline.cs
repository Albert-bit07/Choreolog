namespace ChoreoOS.Dashboard;

// Display only. The canonical event remains available verbatim on every row.
public static class Timeline
{
    public static (string Title, string Context) Describe(string raw)
    {
        var fallback = ("Recorded event", "Open details to inspect the original record");
        var fields = new Dictionary<string,string>(StringComparer.Ordinal);
        foreach (var field in raw.Split(';'))
        {
            var split = field.IndexOf('=');
            if (split <= 0 || !fields.TryAdd(field[..split],field[(split + 1)..])) return fallback;
        }
        if (fields.GetValueOrDefault("schema") != "1" ||
            !fields.TryGetValue("term",out var term) || !fields.TryGetValue("tick",out var tick))
            return fallback;
        var type = fields.GetValueOrDefault("type");
        if (type == "NOOP") return ("Leadership no-op", $"Term {term}   ·   No stage edit");
        if (!fields.TryGetValue("choreo",out var show)) return fallback;
        var title = type switch
        {
            "CHOREOGRAPHY_CREATED" when fields.TryGetValue("width",out var w) &&
                fields.TryGetValue("depth",out var h) => $"Created {show}   ·   {w} × {h} mm",
            "DANCER_ADDED" or "DANCER_MOVED" when fields.TryGetValue("dancer",out var id) &&
                fields.TryGetValue("x",out var x) && fields.TryGetValue("y",out var y) =>
                $"{(type=="DANCER_ADDED"?"Added":"Moved")} {id}   ·   {x}, {y} mm",
            "DANCER_REMOVED" when fields.TryGetValue("dancer",out var removed) => $"Removed {removed}",
            "FORMATION_DEFINED" or "FORMATION_CHANGED" when fields.TryGetValue("formation",out var formation) =>
                $"{(type=="FORMATION_DEFINED"?"Defined":"Changed")} formation {formation}",
            "MUSIC_CUE_TRIGGERED" when fields.TryGetValue("cue",out var music) => $"Music cue {music}",
            "LIGHTING_CUE_TRIGGERED" when fields.TryGetValue("cue",out var light) => $"Lighting cue {light}",
            _ => null
        };
        return title == null ? fallback : (title,$"{show}   ·   Tick {tick}   ·   Term {term}");
    }
}
