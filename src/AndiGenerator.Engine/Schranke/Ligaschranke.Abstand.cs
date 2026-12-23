// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Schranke;

/// <summary>
/// Abstand Heim/Auswärts und Setzliste genähert (für die Teilneuplanung; die genaue Form, siehe <see cref="AbstandGenau"/> und
/// <see cref="SetzlisteGenau"/>, macht die Ausschnitte zu schwer), dazu die 60-km-Regel und die Pausen der Spielverteilung.
/// </summary>
public sealed partial class Ligaschranke
{
    /// <summary>
    /// Wie <c>KernPlan.HinRueckAusserhalb</c>, genähert: Gezählt werden die Gegner, bei denen Hin- und Rückspiel mehr als zwei
    /// Spiele vom Ideal entfernt liegen (Peter, 28.11.2026). Das Modell misst den Abstand zum gespiegelten Plan: Die Lage jedes
    /// Spiels in seiner Halbrunde (0 = erster, 1 = letzter Tag) mal der Zahl der Spiele je Halbrunde; liegt die Lage des
    /// Rückspiels mehr als zwei Spiele neben der des Hinspiels, zählt die Paarung bei beiden Mannschaften. Im gespiegelten Plan
    /// ist alles 0. Nur für Hin- und Rückrunde (auch nur Rückrunde) ohne Doppelrunde; sonst leer.
    /// </summary>
    private List<(int Spalte, double Faktor)> AbstandHeimAuswaerts()
    {
        if (d.Doppelrunde || d.Rundenplanung is not (Rundenplanung.Beide or Rundenplanung.NurRueckrunde) || d.ErstesEchtesDatum.Length < 2)
        {
            return [];
        }

        int spiele = d.N - 1 + (d.N % 2);
        double Lage(double datum, int runde) => Anteil(datum, runde) * spiele;

        var ziel = new List<(int Spalte, double Faktor)>();
        var jeSpiel = termine.ToLookup(t => t.Spiel);
        for (int h = 0; h < d.N; h++)
        {
            for (int g = h + 1; g < d.N; g++)
            {
                // Lage je Halbrunde: Ausdruck über die Termin-Spalten bzw. fest (Vorrunde bei „nur Rückrunde“).
                var lage = new List<(int Spalte, double Faktor)>[2] { [], [] };
                double[] fest = new double[2];
                foreach (int s in d.Paarung[(h * d.N) + g].Concat(d.Paarung[(g * d.N) + h]))
                {
                    foreach ((int spalte, _, int w) in jeSpiel[s])
                    {
                        int r = d.WunschRunde[w];
                        if (r < 2)
                        {
                            lage[r].Add((spalte, Lage(d.WunschDatum[w], r)));
                        }
                    }
                }

                FesterTermin[] vorrunde = feste.Where(f => (f.Heim == h && f.Gast == g) || (f.Heim == g && f.Gast == h)).ToArray();
                foreach ((double datum, int r) in vorrunde.Select(f => (f.Datum, d.RundeZuDatum(f.Datum))).Where(e => e.Item2 < 2))
                {
                    fest[r] += Lage(datum, r);
                }

                if ((lage[0].Count == 0 && vorrunde.Length == 0) || lage[1].Count == 0)
                {
                    continue;
                }

                // |Lage Rückrunde − Lage Hinrunde| ≤ 2 + spiele · y; y zählt bei beiden Mannschaften.
                int y = modell.Zahl(0, 1);
                double konstant = fest[1] - fest[0];
                double spanne = KernPlan.SollspanneHinRueck;
                modell.Zeile([(y, spiele), .. lage[1].Select(e => (e.Spalte, -e.Faktor)), .. lage[0].Select(e => (e.Spalte, e.Faktor))], konstant - spanne, double.PositiveInfinity);
                modell.Zeile([(y, spiele), .. lage[1].Select(e => (e.Spalte, e.Faktor)), .. lage[0].Select(e => (e.Spalte, -e.Faktor))], -konstant - spanne, double.PositiveInfinity);
                ziel.Add((y, 2.0));
            }
        }

        return ziel;
    }

    /// <summary>
    /// Wie <c>KernPlan.Setzliste</c>, genähert: Das Original zählt je Mannschaft die Spiele, die in ihrer Halbrunde zu spät
    /// liegen – das i-te Spiel (ab 0) gegen einen Gegner, der in der Setzliste a Plätze entfernt ist, verletzt sie, wenn
    /// i &gt; N − 1 − a (weit auseinander Gesetzte spielen früh gegeneinander, Nachbarn zuletzt). Das Modell schätzt i aus der
    /// Lage des Termins in seiner Halbrunde; jede Termin-Spalte kostet so viel, wie Mannschaften verletzt wären (0 oder 2).
    /// Ohne Setzliste leer.
    /// </summary>
    private List<(int Spalte, double Faktor)> Setzliste()
    {
        if (!d.HatSetzliste || d.ErstesEchtesDatum.Length == 0)
        {
            return [];
        }

        var ziel = new List<(int Spalte, double Faktor)>();
        foreach ((int spalte, int s, int w) in termine)
        {
            int r = d.WunschRunde[w];
            int heim = d.SetzlistenRang[d.SpielHeim[s]];
            int gast = d.SetzlistenRang[d.SpielGast[s]];
            if (r >= d.ErstesEchtesDatum.Length || heim < 0 || gast < 0)
            {
                continue;
            }

            double i = Anteil(d.WunschDatum[w], r) * Math.Max(0, d.N - 2);
            if (i > d.N - 1 - Math.Abs(heim - gast) + 0.5)
            {
                ziel.Add((spalte, 2.0));
            }
        }

        return ziel;
    }

    /// <summary>Lage eines Datums in seiner Runde: 0 am ersten, 1 am letzten echten Spieltag.</summary>
    private double Anteil(double datum, int runde)
    {
        double von = d.ErstesEchtesDatum[runde];
        double bis = d.LetztesEchtesDatum[runde];
        return bis > von ? Math.Clamp((datum - von) / (bis - von), 0, 1) : 0;
    }

    /// <summary>
    /// Wie <c>KernPlan.SechzigKilometer</c> (genau): ein Auswärtsspiel bei einem Gegner, gegen den unter der Woche nicht gespielt
    /// werden soll, an einem Werktag. Jede solche Termin-Spalte kostet 1.
    /// </summary>
    private List<(int Spalte, double Faktor)> SechzigKilometer()
    {
        if (!d.HatSechzigKilometer)
        {
            return [];
        }

        return termine
            .Where(e => d.KeinWochenspielGegen[(d.SpielGast[e.Spiel] * d.N) + d.SpielHeim[e.Spiel]] && !d.IstWochenendeFuer60Km(d.WunschDatum[e.Wunsch]))
            .Select(e => (e.Spalte, 1.0))
            .ToList();
    }

    /// <summary>
    /// Pausen der Spielverteilung wie <c>KernPlan.ZusatzZaehlen</c>, genau (Peter, 23.12.2026): die Tage zwischen zwei Spielen einer
    /// Mannschaft in derselben Runde über der Grenze g (<see cref="KernDefinition.Pausengrenze"/>).
    /// <para>
    /// Ein Tag x zählt, wenn die Mannschaft schon vor x − g gespielt hat, in den g Tagen vor x nicht und an x oder später wieder: Eine
    /// Pause von a bis b hat genau b − a − g solche Tage. Tage mit denselben möglichen Terminen davor, darin und danach sind eine
    /// Spalte mit ihrer Zahl als Faktor.
    /// </para>
    /// </summary>
    private List<(int Spalte, double Faktor)> Pausen()
    {
        var ziel = new List<(int Spalte, double Faktor)>();
        for (int r = 0; r < d.Runden.Length && r < d.Pausengrenze.Length; r++)
        {
            for (int t = 0; d.RundeZuPlanen[r] && t < d.N; t++)
            {
                (int Tag, int[] Spalten)[] tage = [.. jeMannschaft[t]
                    .Where(i => d.WunschRunde[termine[i].Wunsch] == r)
                    .GroupBy(i => d.WunschTag[termine[i].Wunsch], i => termine[i].Spalte)
                    .OrderBy(g => g.Key)
                    .Select(g => (g.Key, g.ToArray()))];
                if (tage.Length > 1 && tage[^1].Tag - tage[0].Tag > d.Pausengrenze[r])
                {
                    PausenDerMannschaft(ziel, tage, d.Pausengrenze[r]);
                }
            }
        }

        return ziel;
    }

    /// <summary>Die Pausen einer Mannschaft in einer Runde (siehe <see cref="Pausen"/>).</summary>
    private void PausenDerMannschaft(List<(int Spalte, double Faktor)> ziel, (int Tag, int[] Spalten)[] tage, int grenze)
    {
        // Schon[i]: spielt an einem der ersten i Tage; Noch[i]: spielt am i-ten Tag oder später. Eine Mannschaft hat je Runde höchstens
        // N − 1 Spiele, daher auch die Zeile mit allen Spielen zusammen (sie schließt halbe Lösungen aus).
        int n = tage.Length;
        int[] schon = new int[n + 1];
        int[] noch = new int[n + 1];
        for (int i = 1; i <= n; i++)
        {
            schon[i] = Mindestens(tage[i - 1].Spalten, i > 1 ? schon[i - 1] : -1, tage[..i]);
            noch[n - i] = Mindestens(tage[n - i].Spalten, i > 1 ? noch[n - i + 1] : -1, tage[(n - i)..]);
        }

        IEnumerable<(int Davor, int Darin)> stellen = Enumerable.Range(tage[0].Tag + grenze + 1, tage[^1].Tag - tage[0].Tag - grenze)
            .Select(x => (tage.Count(e => e.Tag < x - grenze), tage.Count(e => e.Tag < x)));
        foreach (IGrouping<(int Davor, int Darin), (int Davor, int Darin)> gleiche in stellen.GroupBy(s => s))
        {
            int zuLang = modell.Spalte(0);
            modell.Zeile(
                [(zuLang, 1.0), (schon[gleiche.Key.Davor], -1.0), (noch[gleiche.Key.Darin], -1.0), .. tage[gleiche.Key.Davor..gleiche.Key.Darin].SelectMany(e => e.Spalten).Select(s => (s, 1.0))],
                -1,
                double.PositiveInfinity);
            ziel.Add((zuLang, gleiche.Count()));
        }

        // 1, sobald eines der Spiele am Tag stattfindet oder die vorige Spalte 1 ist.
        int Mindestens(int[] amTag, int vorige, (int Tag, int[] Spalten)[] alle)
        {
            int spalte = modell.Spalte(0);
            modell.Zeile([(spalte, 2.0), .. amTag.Select(s => (s, -1.0))], 0, double.PositiveInfinity);
            modell.Zeile([(spalte, d.N), .. alle.SelectMany(e => e.Spalten).Select(s => (s, -1.0))], 0, double.PositiveInfinity);
            if (vorige >= 0)
            {
                modell.Zeile([(spalte, 1.0), (vorige, -1.0)], 0, double.PositiveInfinity);
            }

            return spalte;
        }
    }
}
