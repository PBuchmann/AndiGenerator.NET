// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Kern;

/// <summary>
/// Teile der neuen Suche, die sich zum Messen einzeln abschalten lassen (<c>andigen vergleich --suche</c>; Peter, 25.12.2026). Ohne
/// Angabe gelten alle. Fällt weg, sobald gemessen ist, was hilft.
/// </summary>
public static class Suchversuch
{
    private static readonly string[] Teile = ["zuege", "locker", "loeser", "gerecht"];

    private static string[] an = Teile;

    /// <summary>Gets, ob Koppeln als Ganzes umziehen (Abkühlsuche).</summary>
    public static bool Zuege => an.Contains("zuege");

    /// <summary>Gets, ob Mindestabstand und Serien unterwegs auch dann wenig wiegen, wenn der Löser den besten Plan fand.</summary>
    public static bool Locker => an.Contains("locker");

    /// <summary>Gets, ob der Löser bei Koppeln mehrere Pläne nebeneinander verbessert und andere Kombinationen offener Wünsche sucht.</summary>
    public static bool Loeser => an.Contains("loeser");

    /// <summary>Gets, ob die Verstöße gleichmäßig auf die Mannschaften verteilt werden sollen.</summary>
    public static bool Gerecht => an.Contains("gerecht");

    /// <summary>Gets or sets, wer mitliest, was die Suche ausprobiert (für <c>andigen vergleich</c>), oder <c>null</c>.</summary>
    public static Action<string>? Protokoll { get; set; }

    /// <summary>Wählt die Teile.</summary>
    /// <param name="text"><c>alles</c>, <c>alt</c> oder Teile mit Pluszeichen, z. B. <c>zuege+locker</c>.</param>
    /// <returns><c>false</c>, wenn der Text unbekannte Teile nennt (dann bleibt alles, wie es ist).</returns>
    public static bool Waehlen(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string[] neu = text switch
        {
            "alles" => Teile,
            "alt" => [],
            _ => text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        };
        if (!neu.All(Teile.Contains))
        {
            return false;
        }

        an = neu;
        return true;
    }
}
