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
            for (int i = 0; i < SpieleAnzahl[t] - 1; i++)
            {
                int zuViel = TageZuLang(t, i);
                if (zuViel <= 0)
                {
                    continue;
                }

                double start = Datum[Spiele[t][i]];
                double ende = Datum[Spiele[t][i + 1]];
                verteilung[t] += zuViel;
                pausen[t].Add((start, ende));
                if (meldungen)
                {
                    verteilungsmeldungen[t].Add(string.Create(
                        CultureInfo.GetCultureInfo("de-DE"),
                        $"Pause von {DelphiDatum.Text(start)} bis {DelphiDatum.Text(ende)} – {DelphiDatum.Trunc(ende) - DelphiDatum.Trunc(start)} Tage, davon {zuViel} zu viel"));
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
            Schlussverstoesse(letzteLaenge),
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
            lang,
            D.Meinl,
            D.WieMeinl ? [.. Enumerable.Range(0, D.N).Select(DichteTage)] : null);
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

        if (D.WieMeinl)
        {
            return HinRueckZuNah(t);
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

    /// <summary>Verstöße beim letzten Spieltag: 1, wenn er zu lang ist; wie Meinl die Mannschaften ohne Spiel in der letzten Woche.</summary>
    /// <param name="zuLang">Ob er zu lang ist.</param>
    /// <returns>Die Anzahl.</returns>
    public int Schlussverstoesse(bool zuLang)
    {
        if (D.WieMeinl)
        {
            return OhneSchlussspiel();
        }

        return zuLang ? 1 : 0;
    }

    /// <summary>
    /// Wie der Meinl-Generator „kein kompletter letzter Spieltag“: je zu planender Runde die Mannschaften, die in der letzten
    /// Kalenderwoche mit Spielen nicht spielen; bei ungerader Mannschaftszahl ist eine spielfrei und zählt nicht.
    /// </summary>
    /// <returns>Die Anzahl.</returns>
    public int OhneSchlussspiel()
    {
        int anzahl = 0;
        for (int r = 0; r < D.Runden.Length; r++)
        {
            if (!D.RundeZuPlanen[r])
            {
                continue;
            }

            int letzte = -1;
            for (int s = 0; s < Tag.Length; s++)
            {
                if (Datum[s] != 0.0 && Runde[s] == r)
                {
                    letzte = Math.Max(letzte, Woche(Tag[s]));
                }
            }

            int fehlen = 0;
            for (int t = 0; letzte >= 0 && t < D.N; t++)
            {
                bool spielt = false;
                for (int i = 0; i < SpieleAnzahl[t] && !spielt; i++)
                {
                    int s = Spiele[t][i];
                    spielt = Datum[s] != 0.0 && Runde[s] == r && Woche(Tag[s]) == letzte;
                }

                fehlen += spielt ? 0 : 1;
            }

            anzahl += Math.Max(0, fehlen - (D.N % 2));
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
        if (D.Meinl == Inseln.Meinlwerte.Mindestabstand)
        {
            return WechselWieMeinl(t);
        }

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
    public int WechselImFenster(int t)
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

        return verstoesse;
    }

    /// <summary>
    /// Die langen Serien einer Mannschaft (<see cref="Inseln.Kostenkriterium.WechselSerie"/>): ab dem dritten Spiel derselben Art in
    /// Folge die Länge der Folge minus 2 (<see cref="StrengerWechsel"/>), bei beiden Wechselregeln gleich (Peter, 24.12.2026; im Fenster
    /// zählte vorher erst die vierte Woche); mit <see cref="KernDefinition.SerieWieMeinl"/> wie im Meinl-Generator.
    /// </summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <returns>Der Zuschlag.</returns>
    public int WechselSerie(int t) => D.SerieWieMeinl ? WechselWieMeinl(t).Serie : StrengerWechsel(t).Serie;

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

    /// <summary>Was die zu engen Spiele einer Mannschaft nach der Wertung des Meinl-Generators kosten, in letzten Spieltagen.</summary>
    /// <param name="t">Die Mannschaft.</param>
    /// <returns>Der Preis (<see cref="Inseln.Meinlwertung.DichterAbstand"/>).</returns>
    internal int DichteTage(int t)
    {
        if (D.Meinl == Inseln.Meinlwerte.Mindestabstand)
        {
            return EngePaare(t);
        }

        int summe = 0;
        int[] liste = Spiele[t];
        for (int i = 0; i + 1 < SpieleAnzahl[t]; i++)
        {
            int a = liste[i];
            int b = liste[i + 1];
            if (Datum[a] != 0.0 && Datum[b] != 0.0 && D.IstInZuPlanenderRunde(Datum[a]) && Abstandsregel.ZuEng(Tag[a], Tag[b], D.Mindestabstand, D.WochenendeDazwischen))
            {
                summe += Inseln.Meinlwertung.DichterAbstand(Tag[b] - Tag[a], D.Mindestabstand, D.WochenendeDazwischen);
            }
        }

        return summe;
    }

    /// <summary>Die Kalenderwoche eines Tages (Montag bis Sonntag; Delphi-Tag 0 ist ein Samstag).</summary>
    private static int Woche(int tag) => (tag + 5) / 7;

    /// <summary>
    /// Der Heim/Auswärts-Wechsel wie im Meinl-Generator (28.12.2026, belegt an fünf Plänen der Verbandsoberliga mit 0, 1, 21, 24 und 24
    /// langen Serien): Es zählt nur das erste Spiel eines Tages. Ist es von derselben Art wie das letzte davor, ist es eine Wiederholung, und wie die
    /// letzten beiden davor, eine lange Serie. Nach zwei Heimspielen an einem Tag kostet das nächste Heimspiel also eine Serie, ein
    /// Heimspiel vor einem solchen Tag nicht. Eine gewünschte Auswärtskoppel über zwei Tage zählt nicht.
    /// </summary>
    private (int Wiederholungen, int Serie) WechselWieMeinl(int t)
    {
        int folge = 0;
        int summe = 0;
        int serie = 0;
        int vorher = -1;
        int[] liste = Spiele[t];
        for (int i = 0; i < SpieleAnzahl[t]; i++)
        {
            int spiel = liste[i];
            if (!Aktiv(spiel))
            {
                continue;
            }

            bool heim = Heim[spiel] == t;
            bool gleich = vorher >= 0 && (Heim[vorher] == t) == heim;
            if (gleich && Tag[vorher] != Tag[spiel] && !AuswaertsUeberZweiTage(t, vorher, spiel))
            {
                summe++;
                serie += folge >= 2 ? 1 : 0;
            }

            folge = gleich ? folge + 1 : 1;
            vorher = spiel;
        }

        return (summe, serie);
    }

    /// <summary>
    /// Die fehlenden Tage zu enger Spiele wie im Meinl-Generator (28.12.2026): je Paar von Spielen an zwei aufeinander folgenden Spieltagen
    /// der Mannschaft, nach zwei Heimspielen am Samstag also doppelt. Spiele am selben Tag und gewünschte Auswärtskoppeln zählen nicht. Auswärtsspiele an beiden Tagen eines
    /// Wochenendes ohne Koppelwunsch kosten viel mehr (<see cref="Inseln.Meinlwertung.AuswaertsAmWochenende"/>).
    /// </summary>
    private int EngePaare(int t)
    {
        int summe = 0;
        int[] liste = Spiele[t];
        for (int i = 0; i + 1 < SpieleAnzahl[t]; i++)
        {
            int a = liste[i];
            int naechster = -1;
            for (int j = i + 1; Datum[a] != 0.0 && D.IstInZuPlanenderRunde(Datum[a]) && j < SpieleAnzahl[t] && Tag[liste[j]] - Tag[a] < D.Mindestabstand; j++)
            {
                int b = liste[j];
                if (Datum[b] == 0.0 || Tag[a] == Tag[b])
                {
                    continue;
                }

                if (naechster >= 0 && Tag[b] != naechster)
                {
                    break;
                }

                naechster = Tag[b];
                if (j == i + 1 && Tag[a] % 7 == 0 && Tag[b] == Tag[a] + 1 && Gast[a] == t && Gast[b] == t && !IstGekoppelt(t, a, b))
                {
                    summe += Inseln.Meinlwertung.AuswaertsAmWochenende;
                }

                summe += AuswaertsUeberZweiTage(t, a, b) ? 0 : Inseln.Meinlwertung.DichterAbstand(Tag[b] - Tag[a], D.Mindestabstand, false);
            }
        }

        return summe;
    }

    /// <summary>Ob zwei Spiele eine gewünschte Auswärtskoppel über zwei Tage sind.</summary>
    private bool AuswaertsUeberZweiTage(int t, int a, int b) => Gast[a] == t && Gast[b] == t && Tag[a] != Tag[b] && IstGekoppelt(t, a, b);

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

    /// <summary>Die Tage aller Pausen einer Mannschaft, die über die Grenze gehen (siehe <see cref="TageZuLang"/>).</summary>
    private int Pausen(int t)
    {
        int zuLang = 0;
        for (int i = 0; i < SpieleAnzahl[t] - 1; i++)
        {
            zuLang += Math.Max(0, TageZuLang(t, i));
        }

        return zuLang;
    }

    /// <summary>
    /// Um wie viele Tage die Pause nach dem i-ten Spiel einer Mannschaft zu lang ist (Peter, 23.12.2026: vorher zählte erst eine Lücke
    /// von zwei Spieltagen im Mittel, viele Pausen von 15 bis 20 Tagen fielen nicht auf): die Tage bis zum nächsten Spiel derselben
    /// Runde über <see cref="KernDefinition.Pausengrenze"/>. Ferien zählen mit, die Zeit zwischen den Runden nicht.
    /// </summary>
    private int TageZuLang(int t, int i)
    {
        int eins = Spiele[t][i];
        int zwei = Spiele[t][i + 1];
        int runde = Runde[eins];
        return runde < 0 || runde != Runde[zwei] || !D.RundeZuPlanen[runde] || Datum[eins] <= 0 || Datum[zwei] <= 0
            ? 0
            : DelphiDatum.Trunc(Datum[zwei]) - DelphiDatum.Trunc(Datum[eins]) - D.Pausengrenze[runde];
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

    /// <summary>Wie der Meinl-Generator „Hin- und Rückspiel zu eng beisammen“: die Gegner mit weniger als <see cref="KernDefinition.TageHinRueck"/> Tagen dazwischen.</summary>
    private int HinRueckZuNah(int t)
    {
        int anzahl = 0;
        int[] liste = Spiele[t];
        for (int i = 0; i < SpieleAnzahl[t]; i++)
        {
            int s = liste[i];
            for (int j = i + 1; j < SpieleAnzahl[t] && Datum[s] != 0.0; j++)
            {
                int q = liste[j];
                if (Heim[q] == Gast[s] && Gast[q] == Heim[s] && Datum[q] != 0.0 && Math.Abs(Tag[q] - Tag[s]) < D.TageHinRueck)
                {
                    anzahl++;
                }
            }
        }

        return anzahl;
    }
}
