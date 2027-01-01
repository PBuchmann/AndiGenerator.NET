// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>
/// Die Liste oben auf der Seite „Ihr Plan“ (Peter, 01.01.2027: „Wir müssen den Vergleich und das Sichten der Pläne direkt auf der ersten
/// Seite machen“): je Zeile ein Plan, der mit den wenigsten Strafpunkten oben, je Spalte ein Ziel, darunter, was bewiesen kein Plan
/// unterbietet.
/// </summary>
/// <param name="Spalten">Die Pflicht und die Ziele, die irgendein Plan verfehlt, das wichtigste zuerst.</param>
/// <param name="Zeilen">Der jetzige Lauf und die früheren, der beste zuerst.</param>
/// <param name="Grenzen">Je Spalte die Grenze, die für alle Pläne gilt.</param>
/// <param name="Weitere">So viele Pläne sind gerade nicht zu sehen.</param>
public sealed record Laufvergleich(IReadOnlyList<Laufvergleichsspalte> Spalten, IReadOnlyList<Laufvergleichszeile> Zeilen, IReadOnlyList<Laufvergleichsgrenze> Grenzen, int Weitere)
{
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Holt, wie viele Strafpunkte bewiesen jeder Plan mindestens hat; ein Strich, solange nichts bewiesen ist.</summary>
    public string Grenzpunkte { get; init; } = "–";

    /// <summary>Holt einen Wert, der angibt, ob es einen Feinschliff gibt, den man ein- und ausblenden kann.</summary>
    public bool HatFeinschliff { get; init; }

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
    /// <param name="mitFeinschliff">Ob auch die Ziele des Feinschliffs zu sehen sind; in den Strafpunkten stecken sie immer.</param>
    /// <returns>Die Liste.</returns>
    public static Laufvergleich Bilden(
        IReadOnlyList<Vergleichsplan> plaene,
        int gezeigt,
        IEnumerable<(Kostenkriterium Kriterium, Zielfarbe Farbe)> ziele,
        (int? Pflicht, IReadOnlyDictionary<Kostenkriterium, int> JeZiel) grenzen,
        IReadOnlyCollection<Kostenkriterium> gewaehlt,
        int hoechstens = int.MaxValue,
        bool mitFeinschliff = true)
    {
        ArgumentNullException.ThrowIfNull(plaene);
        ArgumentNullException.ThrowIfNull(gewaehlt);
        Vergleichsplan messlatte = plaene[gezeigt];
        plaene = [.. plaene.OrderBy(p => p.Strafpunkte)];
        gezeigt = plaene.ToList().FindIndex(p => ReferenceEquals(p, messlatte));
        static int Anzahl(Vergleichsplan p, Kostenkriterium k) => p.Merkmale.Anzahl.GetValueOrDefault(k);
        (Kostenkriterium Kriterium, Zielfarbe Farbe)[] alle = [.. ziele];
        bool mitAbstand = alle.Any(z => z.Kriterium == Kostenkriterium.DreiTageAbstand && z.Farbe.Art != Zielart.Pflicht);
        (Kostenkriterium Kriterium, Zielfarbe Farbe)[] verfehlt =
        [
            .. alle.Where(z => z.Farbe.Art != Zielart.Pflicht && plaene.Any(p => Anzahl(p, z.Kriterium) > 0)

                // Bei weniger als zwei Tagen Abstand liegen beide Spiele meist in einer Woche: Dann stünde zweimal dasselbe da.
                && (z.Kriterium != Kostenkriterium.ZweiSpieleProWoche || !mitAbstand || plaene.Any(p => Anzahl(p, z.Kriterium) != Anzahl(p, Kostenkriterium.DreiTageAbstand)))),
        ];
        bool feinschliff = verfehlt.Any(z => z.Farbe.Art == Zielart.Feinschliff) && verfehlt.Any(z => z.Farbe.Art != Zielart.Feinschliff);
        var spalten = new List<Laufvergleichsspalte> { new(Zielliste.Pflicht, new Zielfarbe(Zielart.Pflicht, 0), [.. alle.Where(z => z.Farbe.Art == Zielart.Pflicht).Select(z => z.Kriterium)], false) };
        spalten.AddRange(verfehlt
            .Where(z => mitFeinschliff || !feinschliff || z.Farbe.Art != Zielart.Feinschliff)
            .Select(z => new Laufvergleichsspalte(Planqualitaet.Name(z.Kriterium), z.Farbe, [z.Kriterium], false)));
        spalten = [.. spalten.Select(s => s with { Gewaehlt = gewaehlt.Count > 0 && s.Kriterien.ToHashSet().SetEquals(gewaehlt) })];

        int[][] zahlen = [.. plaene.Select(p => spalten.Select((s, i) => s.Kriterien.Sum(k => Anzahl(p, k)) + (i == 0 ? p.OhneTermin : 0)).ToArray())];
        Laufvergleichszelle Zelle(int plan, int spalte)
        {
            int zahl = zahlen[plan][spalte];
            bool bewiesen = zahl > 0 && spalten[spalte].Kriterien.Count > 0 && spalten[spalte].Kriterien.All(plaene[plan].Bewiesen.Contains);
            return new Laufvergleichszelle(zahl.ToString("N0", Deutsch), zahl - zahlen[gezeigt][spalte], bewiesen);
        }

        var zeilen = plaene.Select((p, i) => new Laufvergleichszeile(p.Name, p.Zusatz, i == gezeigt, [.. spalten.Select((_, s) => Zelle(i, s))], p.Lauf)
        {
            Rechnet = p.Rechnet,
            Punkte = p.Strafpunkte.ToString("N0", Deutsch),
            Punktehinweis = p.Zusammensetzung,
            Bester = i == 0 && plaene.Count > 1,
        }).ToList();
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

        return new Laufvergleich(spalten, sichtbar, [.. spalten.Select((_, s) => new Laufvergleichsgrenze(Grenze(s)))], zeilen.Count - sichtbar.Count) { HatFeinschliff = feinschliff };

        static bool Immer(Laufvergleichszeile z) => z.Gezeigt || z.Lauf is not { Name.Length: 0 };
    }

    /// <summary>Dieselbe Liste mit der bewiesenen Grenze der Strafpunkte.</summary>
    /// <param name="punkte">So viele hat jeder Plan mindestens, 0 = nichts bewiesen.</param>
    /// <param name="bester">So viele hat der beste Plan der Liste; mehr kann nicht bewiesen sein.</param>
    /// <returns>Die Liste.</returns>
    public Laufvergleich MitGrenze(double punkte, double bester) =>
        this with { Grenzpunkte = punkte < 1 ? "–" : Math.Floor(Math.Min(punkte, bester) + 1e-6).ToString("N0", Deutsch) };
}
