using System;
using System.Linq;
using System.Text.Json;
using Stride.Engine;

namespace McpScripts;

/// <summary>
/// Data tables, curves and localised strings held as JSON on one entity.
/// Rows: {"walker":{"health":50}}. Curves: {"damage":[[0,10],[5,30]]}. Strings: {"greet":{"en":"Hello","fr":"Salut"}}.
/// </summary>
public class McpDataTable : StartupScript
{
    public string Rows { get; set; } = "{}";
    public string Curves { get; set; } = "{}";
    public string Strings { get; set; } = "{}";
    public string Language { get; set; } = "en";

    private JsonElement? rows, curves, strings;

    public T Value<T>(string row, string column)
    {
        rows ??= JsonDocument.Parse(Rows).RootElement;
        return rows.Value.GetProperty(row).GetProperty(column).Deserialize<T>();
    }

    public string[] RowNames()
    {
        rows ??= JsonDocument.Parse(Rows).RootElement;
        return rows.Value.EnumerateObject().Select(p => p.Name).ToArray();
    }

    /// <summary>Linear between points, held flat beyond the ends. Points must be in x order.</summary>
    public float Curve(string name, float x)
    {
        curves ??= JsonDocument.Parse(Curves).RootElement;
        var points = curves.Value.GetProperty(name).EnumerateArray().Select(p => (X: p[0].GetSingle(), Y: p[1].GetSingle())).ToArray();
        int next = Array.FindIndex(points, p => p.X >= x);
        if (next == 0)
            return points[0].Y;
        if (next < 0)
            return points[^1].Y;
        var (a, b) = (points[next - 1], points[next]);
        return a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X);
    }

    /// <summary>The string in Language, else in English, else the key itself.</summary>
    public string Text(string key)
    {
        strings ??= JsonDocument.Parse(Strings).RootElement;
        if (strings.Value.TryGetProperty(key, out var entry))
            foreach (string language in new[] { Language, "en" })
                if (entry.TryGetProperty(language, out var text))
                    return text.GetString();
        return key;
    }
}
