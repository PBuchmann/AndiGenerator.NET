// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Kern;

/// <summary>
/// Anzahlen für Kriterien, die im Original nur Kosten haben (nicht im Original): Spielverteilung, Länge und Überlappung der
/// Spieltage; dazu der Zuschlag, mit dem der Wechsel H/A steigend zählt. Sie erklären die Kosten und gehen in die C-Verstöße des Automodus ein; die Kostentabelle bleibt wie im Original.
/// </summary>
internal sealed partial class KernPlan
{
    /// <summary>
    /// Ab so vielen Spieltagen (im Mittel) zwischen zwei Spielen einer Mannschaft gilt die Lücke als Verstoß gegen die
    /// Spielverteilung – normal ist 1 (am Rand der Runde 1,5).
    /// </summary>
    public const double LueckeAb = 2.0;

    /// <summary>
    /// Je so vielen weiteren Spieltagen (etwa eine Woche ohne Ferien) zählt eine zu lange Pause 1 mehr (Peter, 23.12.2026: Sechs Wochen
    /// zählten so viel wie drei, der Ausreißer fiel nicht auf).
    /// </summary>
    public const double LueckeJe = 0.5;

    /// <summary>Höchstens so viel zählt eine Pause (ab vier Spieltagen); das Modell hat je Stufe eigene Zeilen.</summary>
    public const int LueckeHoechstens = 5;

    /// <summary>Ein Spieltag gilt als zu lang ab dieser Dauer (Tage, auf 10 Mannschaften bezogen wie im Original).</summary>
    internal const double SpieltagTage = 6.0;

    /// <summary>So viele Spiele darf der Abstand von Hin- und Rückspiel vom Ideal abweichen (wie das grüne Band im Diagramm).</summary>
    internal const int SollspanneHinRueck = 2;

    /// <summary>
    /// So viele Kalenderwochen umfasst ein Fenster des Heim/Auswärts-Wechsels (<see cref="Inseln.Kostenkriterium.WechselFenster"/>):
    /// die Woche selbst und vier davor – so zählt auch eine Pause von drei Wochen zwischen zwei Heimspielen.
    /// </summary>
    internal const int FensterWochen = 5;

    /// <summary>
    /// So viele Termine Überhang einer Art im Fenster sind frei: 1 – jedes Doppel zählt. (Peter, 14.12.2026: Mit 2, als Wunsch in
    /// B, kostete die Regel Sperrtermine und verhinderte kaum Serien.)
    /// </summary>
    internal const int FensterUeberhang = 1;

    /// <summary>
    /// So viele Wochen derselben Art in Folge sind frei, bevor der Serienzuschlag der Fensterregel zählt (Peter, 15.12.2026):
    /// Wochen der Mannschaft mit Spiel, unabhängig vom Kalender – auch über die Winterpause. Die Fenster sahen lange Serien
    /// mit spielfreien Wochen dazwischen kaum (Verbandsoberliga: sechs Auswärtswochenenden in Folge).
    /// </summary>
    internal const int SerieFrei = 3;

    /// <summary>Zählt die Verstöße der Kriterien ohne Anzahl im Original.</summary>
    /// <param name="meldungen">Auch die Meldungen dazu (für die Qualitätsansicht).</param>
    /// <returns>Die Anzahlen (und Meldungen).</returns>
    public Zusatzverstoesse ZusatzZaehlen(bool meldungen)
    {
        int[] verteilung = new int[D.N];
        var verteilungsmeldungen = new List<string>[D.N];
        var pausen = new List<(double Start, double Ende)>[D.N];
        for (int t = 0; t < D.N; t++)
        {
            verteilungsmeldungen[t] = [];
            pausen[t] = [];
            foreach ((double start, double ende, double soll) in Luecken(t).Where(l => l.Soll >= LueckeAb))
            {
                int zaehlt = Pausenstufe(soll);
                verteilung[t] += zaehlt;
                pausen[t].Add((start, ende));
                if (meldungen)
                {
                    verteilungsmeldungen[t].Add(string.Create(
                        CultureInfo.GetCultureInfo("de-DE"),
                        $"Pause von {DelphiDatum.Text(start)} bis {DelphiDatum.Text(ende)} – in der Zeit liegen im Mittel {soll:0.0} Spieltage{(zaehlt > 1 ? $", zählt {zaehlt}" : string.Empty)}"));
                }
            }
        }

        int[] zuschlag = new int[D.N];
        int[] hinRueck = new int[D.N];
        int[] serien = new int[D.N];
        int[] lang = new int[D.N];
        for (int t = 0; t < D.N; t++)
        {
            zuschlag[t] = Wechselzuschlag(t);
            hinRueck[t] = HinRueckAusserhalb(t);
            serien[t] = WechselFenster(t);
            lang[t] = WechselSerie(t);
        }

        (int laenge, int ueberlappung, bool letzteLaenge, bool letzteUeberlappung, List<string> spieltage, List<string> letzter, List<int> zuLang, List<int> ueberlappend) = Spieltage(meldungen);
        Koppelstand[] koppeln = KoppelnZaehlen();
        return new Zusatzverstoesse(
            verteilung,
            laenge,
            ueberlappung,
            letzteLaenge ? 1 : 0,
            letzteUeberlappung ? 1 : 0,
            spieltage,
            verteilungsmeldungen.Select(m => (IReadOnlyList<string>)m).ToArray(),
            letzter,
            pausen.Select(p => (IReadOnlyList<(double Start, double Ende)>)p).ToArray(),
            zuLang,
            ueberlappend,
            zuschlag,
            koppeln,
            hinRueck,
            serien,
            D.VieleSperrtermine,
            lang);
    }

    /// <summary>Je Mannschaft die Heimkoppel getrennt nach „unbedingt“ und „wenn möglich“ (leer, wenn die Kostenart nicht zählt).</summary>
    /// <returns>Die Stände in der Reihenfolge der Mannschaften.</returns>
    public Koppelstand[] KoppelnZaehlen()
    {
        var koppeln = new Koppelstand[D.N];
        bool zaehlt = D.Optionen.Fuer(Domain.Optionen.MannschaftsKostenart.Heimkoppel) != Domain.Optionen.Gewichtung.NichtBeruecksichtigen;
        if (zaehlt && D.HatKoppeltermine)
        {
            Sortieren();
        }

        for (int t = 0; t < D.N; t++)
        {
            koppeln[t] = zaehlt && KoppelZaehlen(t) is { } z
                ? new Koppelstand(Math.Max(0, z.SollHart - z.ErreichtHart), Math.Max(0, z.SollWeich - z.ErreichtWeich), z.SollHart, z.SollWeich)
                : Koppelstand.Keiner;
        }

        return koppeln;
    }

    /// <summary>
    /// Die Anzahlen von <see cref="ZusatzZaehlen"/> ohne Meldungen und Listen (für die Suche, die sie bei jedem Plan braucht):
    /// Pausen aller Mannschaften, zu lange und überlappende Spieltage, der letzte zu lang bzw. überlappend, Verstöße gegen die
    /// Zuschlag zum Wechsel H/A (steigend).
    /// </summary>
    public (int Pausen, int Laenge, int Ueberlappung, bool LetzteLaenge, bool LetzteUeberlappung, int Wechselzuschlag) ZusatzAnzahlen()
    {
        int pausen = 0;
        int zuschlag = 0;
        int spieltage = 0;
        for (int t = 0; t < D.N; t++)
        {
            pausen += Pausen(t);
            zuschlag += Wechselzuschlag(t);
            spieltage = Math.Max(spieltage, SpieleAnzahl[t]);
        }

        int laenge = 0;
        int ueberlappung = 0;
        bool letzteLaenge = false;
        bool letzteUeberlappung = false;
        int bisherEnde = int.MinValue;
        for (int i = 0; i < spieltage; i++)
        {
            double max = 0.0;
            double min = 0.0;
            for (int t = 0; t < D.N; t++)
            {
                int s = SpieleAnzahl[t] > i ? Spiele[t][i] : -1;
                double datum = s >= 0 ? Datum[s] : 0.0;
                if (datum != 0.0 && InPlanung[s])
                {
                    max = Math.Max(max, datum);
                    min = min == 0.0 ? datum : Math.Min(min, datum);
                }
            }

            if (max <= 0 || min <= 0)
            {
                continue;
            }

            bool letzter = i == spieltage - 1;
            if ((DelphiDatum.Trunc(max) - DelphiDatum.Trunc(min)) * D.N / 10.0 > SpieltagTage)
            {
                laenge++;
                letzteLaenge |= letzter;
            }

            // Wie Spieltage: Überlappung, wenn ein früherer Spieltag erst an oder nach seinem Beginn endet.
            if (DelphiDatum.Trunc(min) <= bisherEnde)
            {
                ueberlappung++;
                letzteUeberlappung |= letzter;
            }

            bisherEnde = Math.Max(bisherEnde, DelphiDatum.Trunc(max));
        }

        return (pausen, laenge, ueberlappung, letzteLaenge, letzteUeberlappung, zuschlag);
    }

    /// <summary>
    /// Die Gegner einer Mannschaft, bei denen Hin- und Rückspiel mehr als zwei Spiele vom Ideal (Spiele je Runde) entfernt liegen
    /// (Peter, 28.11.2026; <see cref="Zusatzverstoesse.HinRueckAusserhalb"/>). Abstände in eigenen Spielen wie
    /// <c>AbstandHeimAuswaerts</c>; ohne Rückspiele 0.
    /// </summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <returns>Anzahl.</returns>
    public int HinRueckAusserhalb(int t)
    {
        if (D.Rundenplanung is Domain.Optionen.Rundenplanung.Halbrunde or Domain.Optionen.Rundenplanung.NurVorrunde or Domain.Optionen.Rundenplanung.Corona && !D.Doppelrunde)
        {
            return 0;
        }

        Array.Clear(positionenAnzahl);
        int[] liste = Spiele[t];
        int notwendig = 0;
        for (int i = 0; i < SpieleAnzahl[t]; i++)
        {
            if (!NichtNotwendig[liste[i]])
            {
                notwendig++;
            }

            if (Datum[liste[i]] == 0.0)
            {
                continue;
            }

            int gegner = Gegner(t, liste[i]);
            if (positionenAnzahl[gegner] >= MaxRunde - 1)
            {
                continue;
            }

            positionen[(gegner * MaxRunde) + positionenAnzahl[gegner]] = i;
            positionenAnzahl[gegner]++;
        }

        double ideal = (double)notwendig / Math.Max(1, D.Runden.Length);
        int anzahl = 0;
        for (int j = 0; j < D.N; j++)
        {
            for (int i = 0; j != t && i < positionenAnzahl[j] - 1; i++)
            {
                int abstand = positionen[(j * MaxRunde) + i + 1] - positionen[(j * MaxRunde) + i];
                if (Math.Abs(abstand - ideal) > SollspanneHinRueck)
                {
                    anzahl++;
                }
            }
        }

        return anzahl;
    }

    /// <summary>
    /// Der strenge Heim/Auswärts-Wechsel einer Mannschaft (Peter, 14.12.2026): Jedes weitere Spiel derselben Art in Folge zählt 1 –
    /// und als lange Serie (Peter, 23.12.2026, <see cref="WechselSerie(int)"/>) ab dem dritten die Länge der Folge minus 2: H H 1 und 0,
    /// H H H 2 und 1, H H H H 3 und 3; zusammen wie der Wechsel H/A mit seinem Zuschlag (1, 3, 6). Gekoppelte Spiele zählen nicht
    /// und unterbrechen die Folge nicht, ebenso wenig Spieltage ohne Spiel.
    /// </summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <returns>Die Wiederholungen und der Serienzuschlag.</returns>
    public (int Wiederholungen, int Serie) StrengerWechsel(int t)
    {
        int gleich = 0;
        int summe = 0;
        int serie = 0;
        bool letztesHeim = false;
        int[] liste = Spiele[t];
        for (int i = 0; i < SpieleAnzahl[t]; i++)
        {
            if (!Aktiv(liste[i]))
            {
                continue;
            }

            bool heim = Heim[liste[i]] == t;
            if (i != 0)
            {
                if (heim != letztesHeim)
                {
                    gleich = 0;
                }
                else if (liste[i - 1] != Gekoppelt(t, i))
                {
                    serie += gleich;
                    gleich++;
                    summe++;
                }
            }

            letztesHeim = heim;
        }

        return (summe, serie);
    }

    /// <summary>
    /// Der Heim/Auswärts-Wechsel einer Mannschaft im Fenster (Peter, 01.12.2026, <see cref="Zusatzverstoesse.WechselFenster"/>):
    /// je Kalenderwoche (Montag bis Sonntag) ihre Heimtermine minus Auswärtstermine (aktive Spiele; gekoppelte Spiele sind ein
    /// Termin, wie beim Wechsel H/A). Für jede Woche mit Heimtermin zählt der größte Heimüberschuss über <see cref="FensterUeberhang"/>
    /// (1) in einem Fenster aus dieser und bis zu <see cref="FensterWochen"/> − 1 Wochen davor, ebenso für Auswärtstermine. Bei
    /// wöchentlichen Spielen: H A H A zählt 0, H H 1, H H H 3 (1 + 2), H H A A 2; H, drei Wochen spielfrei, H zählt 1. Wochen statt
    /// Tage, damit HiGHS es genau so rechnen kann (Kreisklassen spielen auch unter der Woche). Den Serienzuschlag zählt seit
    /// 16.12.2026 <see cref="WechselSerie(int)"/> für sich.
    /// </summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <returns>Die Verstöße.</returns>
    public int WechselImFenster(int t) => FensterUndSerie(t).Fenster;

    /// <summary>
    /// Der Serienzuschlag einer Mannschaft (Peter, 15. und 16.12.2026, <see cref="Inseln.Kostenkriterium.WechselSerie"/>): In der
    /// Folge ihrer Wochen mit Spiel (spielfreie Wochen zählen nicht, eine Woche mit Heim- und Auswärtstermin beendet jede Serie)
    /// kostet jede reine Heim- bzw. Auswärtswoche ab der <see cref="SerieFrei"/> + 1. in Folge ihre Länge minus
    /// <see cref="SerieFrei"/>: vier in Folge 1, fünf 3 (1 + 2), sechs 6. Bei der strengen Wechselregel
    /// zählt sie schon ab dem dritten Spiel derselben Art in Folge (<see cref="StrengerWechsel"/>).
    /// </summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <returns>Der Zuschlag.</returns>
    public int WechselSerie(int t) => D.Wechselregel == Inseln.Wechselregel.Streng ? StrengerWechsel(t).Serie : FensterUndSerie(t).Serie;

    /// <summary>Summe von <see cref="WechselSerie(int)"/> über alle Mannschaften.</summary>
    /// <returns>Der Zuschlag.</returns>
    public int WechselSerie()
    {
        int summe = 0;
        for (int t = 0; t < D.N; t++)
        {
            summe += WechselSerie(t);
        }

        return summe;
    }

    /// <summary>
    /// Der Heim/Auswärts-Wechsel einer Mannschaft nach der wirksamen Wechselregel (Peter, 14.12.2026,
    /// <see cref="KernDefinition.Wechselregel"/>): streng 1:1 (<see cref="StrengerWechsel"/>) oder im Fenster (<see cref="WechselImFenster"/>).
    /// </summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <returns>Die Verstöße.</returns>
    public int WechselFenster(int t) => D.Wechselregel == Inseln.Wechselregel.Streng ? StrengerWechsel(t).Wiederholungen : WechselImFenster(t);

    /// <summary>Summe von <see cref="WechselFenster(int)"/> über alle Mannschaften.</summary>
    /// <returns>Die Verstöße.</returns>
    public int WechselFenster()
    {
        int summe = 0;
        for (int t = 0; t < D.N; t++)
        {
            summe += WechselFenster(t);
        }

        return summe;
    }

    /// <summary>Der Serienzuschlag der Fensterregel (siehe <see cref="WechselImFenster"/>) aus den Terminen je Woche mit Spiel.</summary>
    /// <param name="heim">Die Heimtermine je Woche.</param>
    /// <param name="auswaerts">Die Auswärtstermine je Woche.</param>
    /// <returns>Der Zuschlag.</returns>
    private static int Serienzuschlag(ReadOnlySpan<int> heim, ReadOnlySpan<int> auswaerts)
    {
        int zuschlag = 0;
        int heimFolge = 0;
        int auswaertsFolge = 0;
        for (int w = 0; w < heim.Length; w++)
        {
            heimFolge = auswaerts[w] > 0 ? 0 : heimFolge + 1;
            auswaertsFolge = heim[w] > 0 ? 0 : auswaertsFolge + 1;
            zuschlag += Math.Max(0, heimFolge - SerieFrei) + Math.Max(0, auswaertsFolge - SerieFrei);
        }

        return zuschlag;
    }

    /// <summary>Was eine Lücke zählt: 0, wenn sie nicht zu lang ist, sonst 1 und je <see cref="LueckeJe"/> weitere Spieltage 1 mehr.</summary>
    /// <param name="soll">So viele Spieltage liegen im Mittel darin.</param>
    /// <returns>0 bis <see cref="LueckeHoechstens"/>.</returns>
    private static int Pausenstufe(double soll)
    {
        int stufe = 0;
        while (stufe < LueckeHoechstens && soll >= LueckeAb + (stufe * LueckeJe))
        {
            stufe++;
        }

        return stufe;
    }

    /// <summary>Fensterverstöße und Serienzuschlag einer Mannschaft (siehe <see cref="WechselImFenster"/>).</summary>
    private (int Fenster, int Serie) FensterUndSerie(int t)
    {
        int[] liste = Spiele[t];
        int anzahl = SpieleAnzahl[t];
        Span<int> wochen = stackalloc int[anzahl];
        Span<int> heim = stackalloc int[anzahl];
        Span<int> auswaerts = stackalloc int[anzahl];
        int n = 0;
        for (int i = 0; i < anzahl; i++)
        {
            int spiel = liste[i];
            if (!Aktiv(spiel) || (i > 0 && liste[i - 1] == Gekoppelt(t, i)))
            {
                continue;
            }

            int woche = (Tag[spiel] + 5) / 7;
            if (n == 0 || wochen[n - 1] != woche)
            {
                wochen[n] = woche;
                heim[n] = 0;
                auswaerts[n] = 0;
                n++;
            }

            if (Heim[spiel] == t)
            {
                heim[n - 1]++;
            }
            else
            {
                auswaerts[n - 1]++;
            }
        }

        int verstoesse = 0;
        for (int w = 0; w < n; w++)
        {
            int summe = 0;
            int heimUeber = 0;
            int auswaertsUeber = 0;
            for (int w1 = w; w1 >= 0 && wochen[w] - wochen[w1] < FensterWochen; w1--)
            {
                summe += heim[w1] - auswaerts[w1];
                heimUeber = Math.Max(heimUeber, summe - FensterUeberhang);
                auswaertsUeber = Math.Max(auswaertsUeber, -summe - FensterUeberhang);
            }

            verstoesse += (heim[w] > 0 ? heimUeber : 0) + (auswaerts[w] > 0 ? auswaertsUeber : 0);
        }

        return (verstoesse, Serienzuschlag(heim[..n], auswaerts[..n]));
    }

    /// <summary>
    /// Der Zuschlag zum Wechsel H/A einer Mannschaft (siehe <see cref="Zusatzverstoesse.Wechselzuschlag"/>): dieselbe Folge wie
    /// <c>WechselHeimAuswaerts</c> (aktive Spiele, gekoppelte zählen nicht), je weiteres Spiel gleicher Art die Länge der Folge
    /// minus 1.
    /// </summary>
    private int Wechselzuschlag(int t)
    {
        int gleich = 0;
        int zuschlag = 0;
        bool letztesHeim = false;
        int[] liste = Spiele[t];
        for (int i = 0; i < SpieleAnzahl[t]; i++)
        {
            if (!Aktiv(liste[i]))
            {
                continue;
            }

            bool heim = Heim[liste[i]] == t;
            if (i != 0)
            {
                if (heim != letztesHeim)
                {
                    gleich = 0;
                }
                else if (liste[i - 1] != Gekoppelt(t, i))
                {
                    gleich++;
                    zuschlag += gleich - 1;
                }
            }

            letztesHeim = heim;
        }

        return zuschlag;
    }

    /// <summary>
    /// Die Lücken zwischen den Spielen einer Mannschaft je Runde wie bei <c>Spielverteilung</c>: Start, Ende und wie viele
    /// Spieltage im Mittel darin liegen (am Rand der Runde +0,5, an Koppelterminen geteilt durch 1,5).
    /// </summary>
    private List<(double Start, double Ende, double Soll)> Luecken(int t)
    {
        var luecken = new List<(double Start, double Ende, double Soll)>();
        for (int runde = 0; runde < D.Runden.Length; runde++)
        {
            for (int i = -1; D.RundeZuPlanen[runde] && i < SpieleAnzahl[t]; i++)
            {
                if (Luecke(t, runde, i, out double start, out double ende, out double soll))
                {
                    luecken.Add((start, ende, soll));
                }
            }
        }

        return luecken;
    }

    /// <summary>Zählt die Pausen einer Mannschaft wie <see cref="Luecken"/> (ohne Liste, für die Suche).</summary>
    private int Pausen(int t)
    {
        int pausen = 0;
        for (int runde = 0; runde < D.Runden.Length; runde++)
        {
            for (int i = -1; D.RundeZuPlanen[runde] && i < SpieleAnzahl[t]; i++)
            {
                if (Luecke(t, runde, i, out _, out _, out double soll))
                {
                    pausen += Pausenstufe(soll);
                }
            }
        }

        return pausen;
    }

    /// <summary>Die Lücke nach dem i-ten Spiel einer Mannschaft (−1: vor dem ersten) in einer Runde, wenn es dort eine gibt.</summary>
    private bool Luecke(int t, int runde, int i, out double start, out double ende, out double soll)
    {
        int[] liste = Spiele[t];
        int spiele = SpieleAnzahl[t];
        bool erstes = false;
        bool letztes = false;
        soll = 0;
        if (i < 0 || runde > Runde[liste[i]])
        {
            start = 0;
            ende = 0;
            if (i + 1 >= spiele || runde != Runde[liste[i + 1]])
            {
                return false;
            }

            erstes = true;
            start = D.ErstesEchtesDatum[runde];
            ende = Datum[liste[i + 1]];
        }
        else if (i >= spiele - 1 || runde < Runde[liste[i + 1]])
        {
            start = 0;
            ende = 0;
            if (runde != Runde[liste[i]])
            {
                return false;
            }

            letztes = true;
            ende = D.LetztesEchtesDatum[runde] + 1;
            start = Datum[liste[i]];
        }
        else
        {
            start = Datum[liste[i]];
            ende = Datum[liste[i + 1]];
        }

        if (ende <= 0 || start <= 0)
        {
            return false;
        }

        soll = D.SollSpiele(erstes ? runde : Runde[liste[i]], start, ende);
        if (!letztes && GekoppeltDanach(t, i + 1) >= 0)
        {
            soll /= 1.5;
        }

        if (!erstes && i > 0 && GekoppeltDanach(t, i - 1) >= 0)
        {
            soll /= 1.5;
        }

        if (erstes || letztes)
        {
            soll += 0.5;
        }

        return true;
    }

    /// <summary>
    /// Wie <c>SpieltagsKosten</c>: Der i-te Spieltag sind die i-ten Spiele aller Mannschaften. Zu lang ist er, wenn er (auf 10
    /// Mannschaften bezogen) mehr als 6 Tage umfasst; er überlappt, wenn er beginnt, bevor ein früherer zu Ende ist.
    /// </summary>
    private (int Laenge, int Ueberlappung, bool LetzteLaenge, bool LetzteUeberlappung, List<string> Meldungen, List<string> Letzter, List<int> ZuLang, List<int> Ueberlappend) Spieltage(bool meldungen)
    {
        int spieltage = 0;
        for (int t = 0; t < D.N; t++)
        {
            spieltage = Math.Max(spieltage, SpieleAnzahl[t]);
        }

        var texte = new List<string>();
        var letzterTexte = new List<string>();
        var maxima = new List<(int Spieltag, double Max)>();
        var zuLang = new List<int>();
        var ueberlappend = new List<int>();
        int laenge = 0;
        int ueberlappung = 0;
        bool letzteLaenge = false;
        bool letzteUeberlappung = false;
        for (int i = 0; i < spieltage; i++)
        {
            double max = 0.0;
            double min = 0.0;
            for (int t = 0; t < D.N; t++)
            {
                int s = SpieleAnzahl[t] > i ? Spiele[t][i] : -1;
                double datum = s >= 0 ? Datum[s] : 0.0;
                if (datum != 0.0 && InPlanung[s])
                {
                    max = Math.Max(max, datum);
                    min = min == 0.0 ? datum : Math.Min(min, datum);
                }
            }

            if (max <= 0 || min <= 0)
            {
                continue;
            }

            bool letzter = i == spieltage - 1;
            int dauer = DelphiDatum.Trunc(max) - DelphiDatum.Trunc(min);
            if (dauer * D.N / 10.0 > SpieltagTage)
            {
                laenge++;
                letzteLaenge |= letzter;
                zuLang.Add(i);
                if (meldungen)
                {
                    texte.Add($"{i + 1}. Spieltag dauert {dauer} Tage: {DelphiDatum.Text(min)} bis {DelphiDatum.Text(max)}");
                    if (letzter)
                    {
                        letzterTexte.Add(texte[^1]);
                    }
                }
            }

            (int Spieltag, double Max)? frueher = maxima.Cast<(int Spieltag, double Max)?>()
                .FirstOrDefault(m => DelphiDatum.Trunc(min) <= DelphiDatum.Trunc(m!.Value.Max));
            if (frueher is { } f)
            {
                ueberlappung++;
                letzteUeberlappung |= letzter;
                ueberlappend.Add(i);
                if (meldungen)
                {
                    texte.Add($"{i + 1}. Spieltag beginnt {DelphiDatum.Text(min)}, der {f.Spieltag + 1}. endet erst {DelphiDatum.Text(f.Max)}");
                    if (letzter)
                    {
                        letzterTexte.Add(texte[^1]);
                    }
                }
            }

            maxima.Add((i, max));
        }

        return (laenge, ueberlappung, letzteLaenge, letzteUeberlappung, texte, letzterTexte, zuLang, ueberlappend);
    }
}
