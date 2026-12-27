// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Kern;

/// <summary>
/// Zielfunktion der Suche beim Glätten von C im Automodus (statt der Kosten des Originals): Sie zählt wie der Automodus –
/// zuerst die harten Fehler, dann die Verstöße in A, dann in B, dann in C (jeder Verstoß einer Stufe zählt gleich); die Kosten
/// des Originals entscheiden nur bei Gleichstand. So hat die Suche dasselbe Ziel wie der Vergleich der Pläne und wie
/// die Teilneuplanung – mit den Kosten des Originals wanderte sie zu Plänen, die mit den Gewichten billiger sind, aber mehr
/// Verstöße in C haben. Gezählt wird wie im Automodus, auch die Pausen der Spielverteilung und die Spieltage.
/// <para>
/// Mit einer <see cref="Grenze"/> (harte Fehler, A, B des besten Plans) zählt jeder Plan darüber zusätzlich
/// <see cref="Strafe"/>: Die Suche mit später Annahme (<see cref="Spaetannahme"/>) darf in C auch schlechtere Pläne annehmen,
/// A und B aber nie schlechter machen.
/// </para>
/// </summary>
internal sealed class Zaehlziel
{
    /// <summary>So viel zählt ein Plan über der <see cref="Grenze"/> zusätzlich.</summary>
    public const double Strafe = 1e15;

    /// <summary>So viel zählt ein harter Fehler.</summary>
    private const double Hart = 1e12;

    /// <summary>So viel zählt ein Verstoß in A (mehr als jede übliche Zahl von Verstößen in B und C zusammen).</summary>
    private const double JeA = 1e9;

    /// <summary>So viel zählt ein Verstoß in B (mehr als jede übliche Zahl von Verstößen in C).</summary>
    private const double JeB = 1e6;

    /// <summary>Anteil der Kosten des Originals (nur zum Entscheiden bei Gleichstand; bleibt unter einem Verstoß).</summary>
    private const double Gleichstand = 1e-9;

    private readonly IReadOnlyList<Stufe> stufen;

    private (int Harte, int A, int B)? grenze;

    /// <summary>Initialisiert das Ziel.</summary>
    /// <param name="stufen">Stufe je Kriterium (Index = <see cref="Kostenkriterium"/>).</param>
    /// <param name="spaetannahme">Länge des Gedächtnisses der späten Annahme (0 = nur Verbesserungen annehmen).</param>
    public Zaehlziel(IReadOnlyList<Stufe> stufen, int spaetannahme = 0)
    {
        this.stufen = stufen;
        Spaetannahme = spaetannahme;
    }

    /// <summary>
    /// Holt die Länge des Gedächtnisses der späten Annahme (Late Acceptance): Ein Suchplatz nimmt einen Plan an, der nicht
    /// schlechter ist als sein Plan vor so vielen Schritten. 0 = nur Verbesserungen (wie im Original).
    /// </summary>
    public int Spaetannahme { get; }

    /// <summary>
    /// Holt oder setzt die Grenze (harte Fehler, Verstöße in A und in B), über der ein Plan <see cref="Strafe"/> zählt;
    /// <c>null</c> = keine. Gesetzt vom Koordinator (der beste Plan), gelesen von allen Suchplätzen.
    /// </summary>
    public (int Harte, int A, int B)? Grenze
    {
        get
        {
            lock (stufen)
            {
                return grenze;
            }
        }

        set
        {
            lock (stufen)
            {
                grenze = value;
            }
        }
    }

    /// <summary>Der Wert eines Plans nach seiner Kostenrechnung (die Anzahlen je Mannschaft und Art sind dann aktuell).</summary>
    /// <param name="plan">Der Plan.</param>
    /// <param name="kosten">Seine Kosten nach dem Original.</param>
    /// <param name="harte">Seine harten Fehler (Spiele ohne Termin, an spielfreien Tagen, nicht erlaubt).</param>
    /// <returns>Der Wert (kleiner ist besser).</returns>
    public double Wert(KernPlan plan, double kosten, int harte)
    {
        Berechnungsoptionen optionen = plan.D.Optionen;
        int a = 0;
        int b = 0;
        int c = 0;
        for (int art = 0; art < KernDefinition.AnzahlArten; art++)
        {
            // Die Spielverteilung zählt unten mit ihren Pausen (die Kostenrechnung hat für sie keine Anzahl); der Wechsel H/A
            // ist durch den Wechsel im Fenster ersetzt (Peter, 30.11. und 01.12.2026).
            if (optionen.Fuer((MannschaftsKostenart)art) == Gewichtung.NichtBeruecksichtigen || art >= stufen.Count
                || art is (int)MannschaftsKostenart.Spielverteilung or (int)MannschaftsKostenart.WechselHeimAuswaerts)
            {
                continue;
            }

            int summe = 0;
            if (art == (int)MannschaftsKostenart.Heimkoppel)
            {
                // „Unbedingt“ zählt in der Stufe von Heimkoppel, „wenn möglich“ in seiner eigenen (Peter, 12.11.2026).
                int weich = 0;
                for (int t = 0; t < plan.D.N; t++)
                {
                    summe += plan.KoppelHart[t];
                    weich += plan.KoppelWeich[t];
                }

                Zuordnen(Kostenkriterium.HeimkoppelWennMoeglich, weich, ref a, ref b, ref c, plan.D.Meinl);
            }
            else if (art == (int)MannschaftsKostenart.AbstandHeimAuswaerts)
            {
                // Gegner außerhalb des Solls statt der größten Abweichung (Peter, 28.11.2026).
                for (int t = 0; t < plan.D.N; t++)
                {
                    summe += plan.HinRueckAusserhalb(t);
                }
            }
            else if (art == (int)MannschaftsKostenart.Sperrtermine)
            {
                // Mannschaften mit vielen Sperrterminen zählen in ihrer eigenen Stufe (Peter, 15.12.2026).
                int viele = 0;
                for (int t = 0; t < plan.D.N; t++)
                {
                    int n = Math.Max(0, plan.KostenAnzahl[(t * KernDefinition.AnzahlArten) + art]);
                    if (plan.D.VieleSperrtermine[t])
                    {
                        viele += n;
                    }
                    else
                    {
                        summe += n;
                    }
                }

                Zuordnen(Kostenkriterium.SperrtermineViele, viele, ref a, ref b, ref c, plan.D.Meinl);
            }
            else
            {
                for (int t = 0; t < plan.D.N; t++)
                {
                    summe += Math.Max(0, plan.KostenAnzahl[(t * KernDefinition.AnzahlArten) + art]);
                }
            }

            if (art == (int)MannschaftsKostenart.DreiTageAbstand && plan.D.Meinl == Meinlwerte.Mindestabstand && stufen[art] == Stufe.C)
            {
                summe = 0;
                for (int t = 0; t < plan.D.N; t++)
                {
                    summe += plan.DichteTage(t);
                }
            }

            switch (stufen[art])
            {
                case Stufe.A:
                    a += summe;
                    break;
                case Stufe.B:
                    b += summe;
                    break;
                default:
                    c += (int)Stufeneinteilung.ImVergleich(Stufe.C, (Kostenkriterium)art, summe, plan.D.Meinl);
                    break;
            }
        }

        if (optionen.VereinsinterneSpieleAmAnfang != Gewichtung.NichtBeruecksichtigen && stufen[(int)Kostenkriterium.VereinsinterneSpieleAmAnfang] != Stufe.C)
        {
            a += plan.TeamsNichtAmAnfang();
        }

        // Wie der Automodus (KernPlan.StufenBewerten): Pausen der Spielverteilung und die Spieltage zählen mit.
        (int pausen, int laenge, int ueberlappung, bool letzteLaenge, bool letzteUeberlappung, _) = plan.ZusatzAnzahlen();
        Zuordnen(Kostenkriterium.Spielverteilung, optionen.Fuer(MannschaftsKostenart.Spielverteilung) != Gewichtung.NichtBeruecksichtigen ? pausen : 0, ref a, ref b, ref c, plan.D.Meinl);
        Zuordnen(Kostenkriterium.Spieltaglaenge, optionen.Spieltag != Gewichtung.NichtBeruecksichtigen ? laenge : 0, ref a, ref b, ref c, plan.D.Meinl);
        Zuordnen(Kostenkriterium.Spieltagueberlappung, optionen.SpieltagUeberlappung != Gewichtung.NichtBeruecksichtigen ? ueberlappung : 0, ref a, ref b, ref c, plan.D.Meinl);
        Zuordnen(Kostenkriterium.LetzterSpieltagLaenge, plan.D.WieMeinl || optionen.LetzterSpieltag != Gewichtung.NichtBeruecksichtigen ? plan.Schlussverstoesse(letzteLaenge) : 0, ref a, ref b, ref c, plan.D.Meinl);
        Zuordnen(Kostenkriterium.LetzterSpieltagUeberlappung, optionen.LetzterSpieltagUeberlappung != Gewichtung.NichtBeruecksichtigen && letzteUeberlappung ? 1 : 0, ref a, ref b, ref c, plan.D.Meinl);
        bool wechsel = optionen.Fuer(MannschaftsKostenart.WechselHeimAuswaerts) != Gewichtung.NichtBeruecksichtigen;
        Zuordnen(Kostenkriterium.WechselFenster, wechsel ? plan.WechselFenster() : 0, ref a, ref b, ref c, plan.D.Meinl);
        Zuordnen(Kostenkriterium.WechselSerie, wechsel ? plan.WechselSerie() : 0, ref a, ref b, ref c, plan.D.Meinl);

        double wert = (Hart * harte) + (JeA * a) + (JeB * b) + c + Math.Min(0.49, kosten * Gleichstand);
        return Grenze is { } g && (harte, a, b).CompareTo(g) > 0 ? Strafe + wert : wert;
    }

    /// <summary>Zählt Verstöße eines Kriteriums zu seiner Stufe.</summary>
    private void Zuordnen(Kostenkriterium k, int anzahl, ref int a, ref int b, ref int c, Meinlwerte meinl)
    {
        if ((int)k >= stufen.Count)
        {
            return;
        }

        switch (stufen[(int)k])
        {
            case Stufe.A:
                a += anzahl;
                break;
            case Stufe.B:
                b += anzahl;
                break;
            default:
                c += (int)Stufeneinteilung.ImVergleich(Stufe.C, k, anzahl, meinl);
                break;
        }
    }
}
