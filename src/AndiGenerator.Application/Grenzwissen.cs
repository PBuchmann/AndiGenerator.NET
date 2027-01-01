// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Schranke;

namespace AndiGenerator.Application;

/// <summary>
/// Was alle Läufe einer Staffel zusammen bewiesen haben (Peter, 01.01.2027). Es gilt, solange sich an Daten, Einstellungen und Einteilung
/// nichts ändert (<see cref="Ligaschranke.Abdruck"/>).
/// </summary>
/// <param name="Abdruck">Wofür es gilt.</param>
/// <param name="Pflicht">Weniger Verstöße gegen die Pflicht hat kein Plan, oder <c>null</c>.</param>
/// <param name="Wuensche">Weniger offene Wünsche hat kein Plan mit bestmöglicher Pflicht, oder <c>null</c>.</param>
/// <param name="Grenzen">Die Grenzen der übrigen Ziele.</param>
public sealed record Grenzwissen(string Abdruck, int? Pflicht, int? Wuensche, IReadOnlyList<Gruppengrenze> Grenzen)
{
    /// <summary>Nimmt auf, was ein Lauf bewiesen hat; was vorher schon höher war, bleibt.</summary>
    /// <param name="lauf">Der Lauf.</param>
    /// <returns>Beides zusammen.</returns>
    public Grenzwissen Mit(Schwerpunktlauf lauf)
    {
        ArgumentNullException.ThrowIfNull(lauf);

        // Die Grenzen nach der ersten Gruppe gelten für alle Pläne, die dort den besten Wert haben. Ist der nicht bewiesen, gelten sie nur für
        // Pläne wie den dieses Laufs, und die nächsten kennen ihn nicht.
        bool bewiesen = lauf.Merkmale is { } m && lauf.Grenzen.Any(g => g.Art == Grenzart.Vorn && g.Summe(m.Anzahl) <= g.Wert);
        return this with
        {
            Pflicht = Hoeher(Pflicht, lauf.SchrankeA),
            Wuensche = Hoeher(Wuensche, lauf.SchrankeB),
            Grenzen = Vereinen(Grenzen, lauf.Grenzen.Where(g => bewiesen || g.Art != Grenzart.Danach)),
        };
    }

    /// <summary>Ein Lauf, der auch weiß, was die früheren bewiesen haben.</summary>
    /// <param name="lauf">Der Lauf.</param>
    /// <returns>Der Lauf mit den höheren Grenzen.</returns>
    public Schwerpunktlauf Ergaenzen(Schwerpunktlauf lauf)
    {
        ArgumentNullException.ThrowIfNull(lauf);
        return lauf with { SchrankeA = Hoeher(Pflicht, lauf.SchrankeA), SchrankeB = Hoeher(Wuensche, lauf.SchrankeB), Grenzen = Vereinen(Grenzen, lauf.Grenzen) };
    }

    private static int? Hoeher(int? a, int? b) => a is null || b > a ? b : a;

    private static IReadOnlyList<Gruppengrenze> Vereinen(IReadOnlyList<Gruppengrenze> alte, IEnumerable<Gruppengrenze> neue)
    {
        List<Gruppengrenze> alle = [.. alte];
        foreach (Gruppengrenze g in neue)
        {
            int i = alle.FindIndex(g.GleicheGruppe);
            if (i < 0)
            {
                alle.Add(g);
            }
            else if (g.Wert > alle[i].Wert)
            {
                alle[i] = g;
            }
        }

        return alle;
    }
}
