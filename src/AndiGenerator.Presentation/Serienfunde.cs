// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Presentation;

/// <summary>Wo lange Serien liegen: Die Bewertung zählt sie nur je Mannschaft, die Saison zeigt ihre Spiele.</summary>
internal static class Serienfunde
{
    /// <summary>Ab so vielen Spielen nur zu Hause oder nur auswärts ist es eine lange Serie.</summary>
    private const int Ab = 3;

    /// <summary>Bildet je Spiel einer langen Serie eine Fundstelle.</summary>
    /// <param name="plan">Der Plan.</param>
    /// <param name="bewertung">Seine Bewertung; nur Mannschaften, bei denen sie Serien zählt, kommen vor.</param>
    /// <returns>Die Fundstellen.</returns>
    public static IReadOnlyList<Fundstelle> Bilden(IReadOnlyList<Spiel> plan, Planbewertung bewertung)
    {
        int[] gezaehlt = Gerechtigkeit.JeMannschaft(bewertung, Kostenkriterium.WechselSerie);
        return
        [
            .. bewertung.Mannschaften
                .Where((_, t) => t < gezaehlt.Length && gezaehlt[t] > 0)
                .SelectMany(m => Serien([.. plan.Where(s => s.Zeitpunkt is not null && (s.Heim == m.Name || s.Gast == m.Name)).OrderBy(s => s.Zeitpunkt)], m.Name)),
        ];
    }

    private static IEnumerable<Fundstelle> Serien(Spiel[] spiele, string mannschaft)
    {
        int von = 0;
        while (von < spiele.Length)
        {
            bool heim = spiele[von].Heim == mannschaft;
            int bis = von;
            while (bis + 1 < spiele.Length && spiele[bis + 1].Heim == mannschaft == heim)
            {
                bis++;
            }

            int laenge = bis - von + 1;
            for (int i = von; laenge >= Ab && i <= bis; i++)
            {
                DateTime tag = spiele[i].Zeitpunkt!.Value;
                yield return new Fundstelle((MannschaftsKostenart)(int)Kostenkriterium.WechselSerie, mannschaft, tag, tag, $"{laenge} {(heim ? "Heimspiele" : "Auswärtsspiele")} hintereinander");
            }

            von = bis + 1;
        }
    }
}
