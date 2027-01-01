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
    /// <param name="ziele">Die Ziele mit ihrer Gruppe und Farbe, die wichtigsten zuerst.</param>
    /// <param name="ohneTermin">Name, Gruppe und Farbe der Spiele ohne gültigen Termin.</param>
    /// <param name="verteilung">Name und Farbe dessen, was zu keinem Ziel gehört.</param>
    /// <param name="zeit">Die Rechenzeit jetzt.</param>
    /// <returns>Die Kurve.</returns>
    public static Kurvenbild Bilden(
        Zielverlauf verlauf,
        IReadOnlyList<(Kostenkriterium Kriterium, string Gruppe, Zielfarbe Farbe)> ziele,
        (string Name, string Gruppe, Zielfarbe Farbe) ohneTermin,
        (string Name, Zielfarbe Farbe) verteilung,
        TimeSpan zeit)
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
            double[] luecke = [plan.OhneTermin, .. ziele.Select(z => Luecke(plan, z.Kriterium, grenzen)), Math.Max(0, plan.Punkte.Summe - ziele.Sum(z => plan.Punkte.JeKriterium.GetValueOrDefault(z.Kriterium)))];

            // Die Grenze steigt nur: Was für einen früheren Plan bewiesen war, gilt auch für diesen.
            double grenze = plan.Summe - luecke.Sum();
            if (grenze < hoechste && hoechste < plan.Summe)
            {
                double faktor = (plan.Summe - hoechste) / (plan.Summe - grenze);
                luecke = [.. luecke.Select(l => l * faktor)];
                grenze = hoechste;
            }

            hoechste = Math.Max(hoechste, grenze);
            staende.Add(new Kurvenstand(t, plan.Summe, grenze, luecke, p > vorher ? Geaendert(plaene[vorher], plan, ziele) : string.Empty));
        }

        IReadOnlyDictionary<Kostenkriterium, double> jetzt = Grenzen(verlauf, g, plaene[^1]);
        Kurvenschicht[] schichten =
        [
            new(ohneTermin.Name, ohneTermin.Gruppe, ohneTermin.Farbe, 0, 0, false),
            .. ziele.Select(z => new Kurvenschicht(
                Planqualitaet.Name(z.Kriterium),
                z.Gruppe,
                z.Farbe,
                plaene[^1].Anzahl.GetValueOrDefault(z.Kriterium),
                Ganz(jetzt.GetValueOrDefault(z.Kriterium)),
                g >= 0 && Zielgrenzen.Partner(verlauf.Grenzen[g].JeGruppe, z.Kriterium, plaene[^1].Anzahl).Count > 0)),
            new(verteilung.Name, string.Empty, verteilung.Farbe, 0, 0, false),
        ];
        return new Kurvenbild(staende, schichten, zeit);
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

    private static string Geaendert(Summenpunkt vorher, Summenpunkt jetzt, IReadOnlyList<(Kostenkriterium Kriterium, string Gruppe, Zielfarbe Farbe)> ziele) =>
        Kurvenbild.Geaendert(ziele.Select(z => (Planqualitaet.Name(z.Kriterium), jetzt.Anzahl.GetValueOrDefault(z.Kriterium) - vorher.Anzahl.GetValueOrDefault(z.Kriterium))));
}
