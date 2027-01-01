// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Liste oben auf der Seite „Ihr Plan“ (Peter, 01.01.2027: „Wir müssen den Vergleich und das Sichten der Pläne direkt auf der ersten
/// Seite machen“): je Zeile ein Plan, je Spalte ein Ziel, darunter, was bewiesen kein Plan unterbietet.
/// </summary>
/// <param name="Spalten">Die Pflicht und die Ziele, die irgendein Plan verfehlt, das wichtigste zuerst.</param>
/// <param name="Zeilen">Der jetzige Lauf und die früheren.</param>
/// <param name="Grenzen">Je Spalte die Grenze, die für alle Pläne gilt.</param>
/// <param name="Weitere">So viele Pläne sind gerade nicht zu sehen.</param>
public sealed record Laufvergleich(IReadOnlyList<Laufvergleichsspalte> Spalten, IReadOnlyList<Laufvergleichszeile> Zeilen, IReadOnlyList<Laufvergleichsgrenze> Grenzen, int Weitere)
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Holt einen Wert, der angibt, ob für irgendein Ziel eine Grenze bewiesen ist.</summary>
    public bool HatGrenzen => Grenzen.Any(g => g.Wert is not null);

    /// <summary>Holt einen Wert, der angibt, ob Pläne fehlen.</summary>
    public bool HatWeitere => Weitere > 0;

    /// <summary>Holt die Aufschrift des Knopfs, der alle Pläne zeigt.</summary>
    public string Weiteretext => Weitere == 1 ? "1 weiteren Plan zeigen" : $"{Weitere} weitere Pläne zeigen";

    /// <summary>Bildet die Liste.</summary>
    /// <param name="plaene">Die Pläne.</param>
    /// <param name="gezeigt">Die Nummer des gezeigten Plans; an ihm werden die anderen gemessen.</param>
    /// <param name="ziele">Die Ziele mit ihrer Farbe, das wichtigste zuerst.</param>
    /// <param name="grenzen">Was bewiesen in keinem Plan seltener vorkommt, oder leer; <c>null</c> als Wert der Pflicht heißt: nichts bewiesen.</param>
    /// <param name="gewaehlt">Die Kriterien der gewählten Spalte, oder leer.</param>
    /// <param name="hoechstens">So viele Zeilen sind zu sehen; die gezeigte, die des jetzigen Laufs und alle mit eigenem Namen immer.</param>
    /// <returns>Die Liste.</returns>
    public static Laufvergleich Bilden(
        IReadOnlyList<Vergleichsplan> plaene,
        int gezeigt,
        IEnumerable<(Kostenkriterium Kriterium, Zielfarbe Farbe)> ziele,
        (int? Pflicht, IReadOnlyDictionary<Kostenkriterium, int> JeZiel) grenzen,
        IReadOnlyCollection<Kostenkriterium> gewaehlt,
        int hoechstens = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(plaene);
        ArgumentNullException.ThrowIfNull(gewaehlt);
        (Kostenkriterium Kriterium, Zielfarbe Farbe)[] alle = [.. ziele];
        var spalten = new List<Laufvergleichsspalte> { new(Zielliste.Pflicht, new Zielfarbe(Zielart.Pflicht, 0), [.. alle.Where(z => z.Farbe.Art == Zielart.Pflicht).Select(z => z.Kriterium)], false) };
        spalten.AddRange(alle
            .Where(z => z.Farbe.Art != Zielart.Pflicht && plaene.Any(p => p.Merkmale.Anzahl.GetValueOrDefault(z.Kriterium) > 0))
            .Select(z => new Laufvergleichsspalte(Planqualitaet.Name(z.Kriterium), z.Farbe, [z.Kriterium], false)));
        spalten = [.. spalten.Select(s => s with { Gewaehlt = gewaehlt.Count > 0 && s.Kriterien.ToHashSet().SetEquals(gewaehlt) })];

        int[][] zahlen = [.. plaene.Select(p => spalten.Select((s, i) => s.Kriterien.Sum(k => p.Merkmale.Anzahl.GetValueOrDefault(k)) + (i == 0 ? p.OhneTermin : 0)).ToArray())];
        Laufvergleichszelle Zelle(int plan, int spalte)
        {
            int[] je = [.. zahlen.Select(z => z[spalte])];
            int mehr = je[plan] - je[gezeigt];
            bool bewiesen = je[plan] > 0 && spalten[spalte].Kriterien.Count > 0 && spalten[spalte].Kriterien.All(plaene[plan].Bewiesen.Contains);
            return new Laufvergleichszelle(je[plan].ToString("N0", Deutsch), mehr, je[plan] == je.Min() && je.Max() > je.Min(), bewiesen);
        }

        var zeilen = plaene.Select((p, i) => new Laufvergleichszeile(p.Name, p.Zusatz, i == gezeigt, [.. spalten.Select((_, s) => Zelle(i, s))], p.Lauf) { Rechnet = p.Rechnet }).ToList();
        int frei = hoechstens - zeilen.Count(Immer);
        List<Laufvergleichszeile> sichtbar = [.. zeilen.Where(z => Immer(z) || frei-- > 0)];

        // Ein Plan mit schlechterer Pflicht kann darunter liegen; die Grenze gilt bei bestmöglicher.
        int? Grenze(int spalte)
        {
            int? g = spalte == 0 ? grenzen.Pflicht : null;
            if (spalte > 0 && grenzen.JeZiel.TryGetValue(spalten[spalte].Kriterien[0], out int allein))
            {
                g = Math.Min(allein, zahlen.Min(z => z[spalte]));
            }

            return g;
        }

        return new Laufvergleich(spalten, sichtbar, [.. spalten.Select((_, s) => new Laufvergleichsgrenze(Grenze(s)))], zeilen.Count - sichtbar.Count);

        static bool Immer(Laufvergleichszeile z) => z.Gezeigt || z.Lauf is not { Name.Length: 0 };
    }
}
