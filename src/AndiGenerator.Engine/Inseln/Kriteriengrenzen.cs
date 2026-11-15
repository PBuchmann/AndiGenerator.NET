// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Grenzen des Staffelleiters je Kriterium (Peter, 09.11.2026): höchstens so viele Verstöße, wenn möglich. Gespeichert mit der
/// Staffel als Text, z. B. <c>Sperrtermine=3;ParalleleSpiele=10</c>; im Automodus zählt jeder Verstoß darüber wie ein harter
/// Fehler (<see cref="Automodus.GrenzenSetzen"/>).
/// </summary>
public static class Kriteriengrenzen
{
    /// <summary>Liest die Grenzen aus dem Text; Unbekanntes wird übergangen.</summary>
    /// <param name="text">Der Text, oder <c>null</c>/leer für keine Grenzen.</param>
    /// <returns>Je Kriterium die Grenze (leer, wenn keine).</returns>
    public static IReadOnlyDictionary<Kostenkriterium, int> Lesen(string? text)
    {
        var grenzen = new Dictionary<Kostenkriterium, int>();
        foreach (string teil in (text ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] paar = teil.Split('=', 2, StringSplitOptions.TrimEntries);
            if (paar.Length == 2 && Enum.TryParse(paar[0], out Kostenkriterium k) && Enum.IsDefined(k) && Stufeneinteilung.HatAnzahl(k)
                && int.TryParse(paar[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int wert) && wert >= 0)
            {
                grenzen[k] = wert;
            }
        }

        return grenzen;
    }

    /// <summary>Schreibt die Grenzen als Text (in der Reihenfolge der Kriterien).</summary>
    /// <param name="grenzen">Je Kriterium die Grenze.</param>
    /// <returns>Der Text, leer ohne Grenzen.</returns>
    public static string Text(IReadOnlyDictionary<Kostenkriterium, int> grenzen)
    {
        ArgumentNullException.ThrowIfNull(grenzen);
        return string.Join(";", grenzen.OrderBy(e => e.Key).Select(e => string.Create(CultureInfo.InvariantCulture, $"{e.Key}={e.Value}")));
    }

    /// <summary>Setzt oder löscht die Grenze eines Kriteriums.</summary>
    /// <param name="grenzen">Die bisherigen Grenzen.</param>
    /// <param name="kriterium">Das Kriterium.</param>
    /// <param name="wert">Die neue Grenze, oder <c>null</c> zum Löschen.</param>
    /// <returns>Die neuen Grenzen.</returns>
    public static IReadOnlyDictionary<Kostenkriterium, int> Mit(IReadOnlyDictionary<Kostenkriterium, int> grenzen, Kostenkriterium kriterium, int? wert)
    {
        ArgumentNullException.ThrowIfNull(grenzen);
        var neu = new Dictionary<Kostenkriterium, int>(grenzen);
        if (wert is int w && w >= 0)
        {
            neu[kriterium] = w;
        }
        else
        {
            neu.Remove(kriterium);
        }

        return neu;
    }
}
