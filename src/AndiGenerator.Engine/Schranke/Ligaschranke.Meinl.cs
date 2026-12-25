// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;

namespace AndiGenerator.Engine.Schranke;

/// <summary>Was das Modell nach der Wertung des Meinl-Generators anders zählt (<see cref="Meinlwertung"/>, Peter, 25.12.2026).</summary>
public sealed partial class Ligaschranke
{
    /// <summary>So viele der letzten Wochen einer Runde kommen als letzte Woche mit Spielen in Frage.</summary>
    private const int Schlusswochen = 4;

    /// <summary>Wie <c>KernPlan.HinRueckZuNah</c>: Hin- und Rückspiel mit weniger als <see cref="Meinlwertung.TageHinRueck"/> Tagen dazwischen, gezählt bei beiden.</summary>
    private List<(int Spalte, double Faktor)> HinRueckZuNah()
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        if (d.Doppelrunde || d.Rundenplanung is not (Rundenplanung.Beide or Rundenplanung.NurRueckrunde))
        {
            return ziel;
        }

        ILookup<int, (int Spalte, int Spiel, int Wunsch)> jeSpiel = termine.ToLookup(t => t.Spiel);
        for (int h = 0; h < d.N; h++)
        {
            for (int g = h + 1; g < d.N; g++)
            {
                var tage = new List<(int Spalte, double Faktor)>[] { [], [] };
                foreach (int s in d.Paarung[(h * d.N) + g].Concat(d.Paarung[(g * d.N) + h]))
                {
                    foreach ((int spalte, _, int w) in jeSpiel[s].Where(e => d.WunschRunde[e.Wunsch] < 2))
                    {
                        tage[d.WunschRunde[w]].Add((spalte, d.WunschTag[w]));
                    }
                }

                FesterTermin[] vorrunde = [.. feste.Where(f => ((f.Heim == h && f.Gast == g) || (f.Heim == g && f.Gast == h)) && d.RundeZuDatum(f.Datum) == 0)];
                if (tage[1].Count == 0 || (tage[0].Count == 0 && vorrunde.Length == 0))
                {
                    continue;
                }

                // Rückspiel − Hinspiel + 80 · y ≥ 80, die Tage gemessen ab dem frühesten.
                double fest = vorrunde.Sum(f => (double)(int)f.Datum);
                double ab = Math.Min(tage[0].Count == 0 ? fest : tage[0].Min(e => e.Faktor), tage[1].Min(e => e.Faktor));
                int y = modell.Spalte(0);
                modell.Zeile(
                    [(y, Meinlwertung.TageHinRueck), .. tage[1].Select(e => (e.Spalte, e.Faktor - ab)), .. tage[0].Select(e => (e.Spalte, ab - e.Faktor))],
                    Meinlwertung.TageHinRueck + (vorrunde.Length > 0 ? fest - ab : 0),
                    double.PositiveInfinity);
                ziel.Add((y, 2));
            }
        }

        return ziel;
    }

    /// <summary>
    /// Wie <c>KernPlan.OhneSchlussspiel</c>: je Runde die Mannschaften ohne Spiel in der letzten Woche mit Spielen. Welche der letzten
    /// Wochen das ist, wählt das Modell; danach liegt kein Spiel mehr.
    /// </summary>
    private List<(int Spalte, double Faktor)> Schlussspieltag()
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        for (int r = 0; r < d.Runden.Length; r++)
        {
            int runde = r;
            ILookup<int, int> jeWoche = Enumerable.Range(0, termine.Count).Where(i => d.WunschRunde[termine[i].Wunsch] == runde).ToLookup(i => Woche(d.WunschTag[termine[i].Wunsch]));
            int[] wochen = [.. jeWoche.Select(g => g.Key).OrderDescending().Take(Schlusswochen)];
            if (!d.RundeZuPlanen[r] || wochen.Length == 0)
            {
                continue;
            }

            int[] letzte = [.. wochen.Select(_ => modell.Spalte(0))];
            modell.Zeile(letzte, 1, 1);
            for (int w = 1; w < wochen.Length; w++)
            {
                // Kein Spiel nach der letzten Woche.
                double[] frueher = [.. letzte.Select((_, i) => i >= w ? 1.0 : 0.0)];
                foreach (int i in jeWoche[wochen[w - 1]])
                {
                    modell.Zeile([(termine[i].Spalte, 1.0), .. letzte.Select((c, j) => (c, frueher[j])).Where(e => e.Item2 > 0)], double.NegativeInfinity, 1);
                }
            }

            for (int t = 0; t < d.N; t++)
            {
                int fehlt = modell.Spalte(0);
                ziel.Add((fehlt, 1));
                for (int w = 0; w < wochen.Length; w++)
                {
                    HashSet<int> eigene = [.. jeMannschaft[t]];
                    modell.Zeile([(fehlt, 1.0), (letzte[w], -1.0), .. jeWoche[wochen[w]].Where(eigene.Contains).Select(i => (termine[i].Spalte, 1.0))], 0, double.PositiveInfinity);
                }
            }
        }

        return ziel;
    }
}
