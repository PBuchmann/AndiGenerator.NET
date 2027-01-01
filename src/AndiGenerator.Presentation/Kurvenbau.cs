// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Bildet die Kurve der Seite „Ihr Plan“ aus den Plänen und den Grenzen des Laufs.</summary>
internal static class Kurvenbau
{
    /// <summary>Ab diesem Rest gilt ein Ziel als am Ziel (Rundung).</summary>
    private const double Genau = 1e-6;

    /// <summary>Bildet die Kurve.</summary>
    /// <param name="verlauf">Der Verlauf mit mindestens einem Plan.</param>
    /// <param name="ziele">Die Ziele, die wichtigsten zuerst.</param>
    /// <param name="zeit">Die Rechenzeit jetzt.</param>
    /// <returns>Die Kurve.</returns>
    public static Kurvenbild Bilden(Zielverlauf verlauf, IReadOnlyList<Kostenkriterium> ziele, TimeSpan zeit)
    {
        IReadOnlyList<Summenpunkt> plaene = verlauf.Punkte;
        var staende = new List<Kurvenstand>();
        double hoechste = 0;
        int p = 0;
        int g = -1;
        foreach (TimeSpan t in plaene.Select(x => x.Zeit).Concat(verlauf.Grenzen.Select(x => x.Zeit).Where(x => x > plaene[0].Zeit)).Distinct().Order())
        {
            int vorher = p;
            while (p + 1 < plaene.Count && plaene[p + 1].Zeit <= t)
            {
                p++;
            }

            while (g + 1 < verlauf.Grenzen.Count && verlauf.Grenzen[g + 1].Zeit <= t)
            {
                g++;
            }

            Summenpunkt plan = plaene[p];
            IReadOnlyDictionary<Kostenkriterium, double> grenzen = Grenzen(verlauf, g, plan);

            // Was zu keinem Ziel gehört (ungleiche Verteilung, Spiele ohne Termin), könnte jeder Plan vermeiden.
            double grenze = ziele.Sum(k => plan.Punkte.JeKriterium.GetValueOrDefault(k) - Luecke(plan, k, grenzen));

            // Die Grenze steigt nur: Was für einen früheren Plan bewiesen war, gilt auch für diesen.
            grenze = grenze < hoechste && hoechste < plan.Summe ? hoechste : grenze;
            hoechste = Math.Max(hoechste, grenze);
            staende.Add(new Kurvenstand(t, plan.Summe, grenze, p > vorher ? Geaendert(plaene[vorher], plan, ziele) : string.Empty));
        }

        return new Kurvenbild(staende, zeit);
    }

    /// <summary>Eine Grenze in ganzen Verstößen.</summary>
    /// <param name="grenze">Die Grenze.</param>
    /// <returns>Abgerundet, damit sie nicht mehr verspricht, als bewiesen ist.</returns>
    public static int Ganz(double grenze) => (int)Math.Floor(grenze + Genau);

    private static IReadOnlyDictionary<Kostenkriterium, double> Grenzen(Zielverlauf verlauf, int stand, Summenpunkt plan) =>
        stand < 0 ? new Dictionary<Kostenkriterium, double>() : Zielgrenzen.Verteilen(verlauf.Grenzen[stand].JeGruppe, verlauf.Grenzen[stand].Bewiesen, plan.Anzahl);

    private static double Luecke(Summenpunkt plan, Kostenkriterium k, IReadOnlyDictionary<Kostenkriterium, double> grenzen)
    {
        int anzahl = plan.Anzahl.GetValueOrDefault(k);
        double rest = anzahl == 0 ? 0 : 1 - (grenzen.GetValueOrDefault(k) / anzahl);
        return rest < Genau ? 0 : plan.Punkte.JeKriterium.GetValueOrDefault(k) * rest;
    }

    private static string Geaendert(Summenpunkt vorher, Summenpunkt jetzt, IReadOnlyList<Kostenkriterium> ziele) =>
        Kurvenbild.Geaendert(ziele.Select(k => (Laufvergleichsspalte.Kurzname(k), jetzt.Anzahl.GetValueOrDefault(k) - vorher.Anzahl.GetValueOrDefault(k))));
}
