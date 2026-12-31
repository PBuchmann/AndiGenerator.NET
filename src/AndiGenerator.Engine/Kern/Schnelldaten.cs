// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Kern;

/// <summary>
/// Alles, was sich an einer Staffel während der <see cref="Abkuehlsuche"/> nicht ändert, als Tabellen für den <see cref="Schnellplan"/>
/// (31.12.2026): Was je Termin, Tag oder Gegner feststeht, wird einmal gerechnet statt bei jedem Zug. Alle Fäden lesen dieselben Tabellen.
/// </summary>
internal sealed class Schnelldaten
{
    /// <summary>Der Termin lässt sich mit einem zweiten Heimspiel koppeln.</summary>
    public const int Koppel = 1;

    /// <summary>„Unbedingt“.</summary>
    public const int Hart = 2;

    /// <summary>Die Koppel zählt als erfüllter Wunsch (nicht nur „möglich“).</summary>
    public const int Gewuenscht = 4;

    /// <summary>Gewünscht sind zwei Spiele am selben Tag.</summary>
    public const int AmTag = 8;

    /// <summary>Zweitzeit einer Heimkoppel: nur mit einem anderen Heimspiel am selben Tag.</summary>
    public const int Zweitzeit = 16;

    /// <summary>Zweitzeit einer Auswärtskoppel: nur für einen Gast, der am selben Tag noch ein Auswärtsspiel hat.</summary>
    public const int AuswaertsZweitzeit = 32;

    /// <summary>Ein Ausweichtermin der Heimmannschaft.</summary>
    public const int Ausweich = 64;

    /// <summary>An einem spielfreien Tag.</summary>
    public const int Spielfrei = 128;

    /// <summary>Am Wochenende (60-km-Regel).</summary>
    public const int Wochenende = 256;

    /// <summary>Initialisiert die Tabellen.</summary>
    /// <param name="plan">Ein Plan der Staffel mit den vorgegebenen Spielen.</param>
    /// <param name="gewichte">Die Gewichte.</param>
    public Schnelldaten(KernPlan plan, Abkuehlgewichte gewichte)
    {
        D = plan.D;
        Gewichte = gewichte;
        N = D.N;
        Runden = D.Runden.Length;
        Spiele = plan.AnzahlErlaubt;
        Heim = D.SpielHeim;
        Gast = D.SpielGast;

        // Vorgegebene Spiele außerhalb der Wunschtermine bekommen einen eigenen Termin.
        int wuensche = D.WunschDatum.Length;
        int[] ohneWunsch = [.. Enumerable.Range(0, Spiele).Where(s => plan.Fest[s] && plan.Datum[s] != 0.0 && plan.Wunsch[s] < 0)];
        Wunschtermine = wuensche;
        Datum = [.. D.WunschDatum, .. ohneWunsch.Select(s => plan.Datum[s])];
        Tag = [.. Datum.Select(DelphiDatum.Trunc)];
        Runde = [.. Datum.Select(D.RundeZuDatum)];
        Woche = [.. Tag.Select(t => (t + 5) / 7)];
        Spielwoche = [.. Datum.Select(DelphiDatum.InterneWochennummer)];
        Parallele = [.. D.WunschParallele, .. ohneWunsch.Select(s => plan.MaxHeim[s])];
        Halle = [.. D.WunschHalle, .. ohneWunsch.Select(plan.Halle)];
        Lokal = [.. D.WunschLokal, .. ohneWunsch.Select(plan.Lokal)];
        ErsterTag = Tag.Length == 0 ? 0 : Tag.Min() - 1;
        Tage = Tag.Length == 0 ? 0 : Tag.Max() - ErsterTag + 2;
        Fest = new int[Spiele];
        Beweglich = [.. Enumerable.Range(0, Spiele).Where(s => !plan.Fest[s] && !plan.NichtNotwendig[s])];
        for (int s = 0; s < Spiele; s++)
        {
            int ohne = Array.IndexOf(ohneWunsch, s);
            int termin = ohne >= 0 ? wuensche + ohne : plan.Wunsch[s];
            Fest[s] = plan.Fest[s] && plan.Datum[s] != 0.0 ? termin : -1;
        }

        Merkmale = new int[Datum.Length];
        for (int t = 0; t < N; t++)
        {
            for (int w = D.WunschStart[t]; w < D.WunschStart[t + 1]; w++)
            {
                Merkmale[w] = Merkmal(D.WunschOptionen[w]) | (D.HatAusweichtermine && Array.BinarySearch(D.Ausweichtage[t], (double)Tag[w]) >= 0 ? Ausweich : 0) | (D.WunschSpielfrei[w] ? Spielfrei : 0);
            }
        }

        for (int i = 0; i < ohneWunsch.Length; i++)
        {
            Merkmale[wuensche + i] = D.HatAusweichtermine && Array.BinarySearch(D.Ausweichtage[Heim[ohneWunsch[i]]], (double)Tag[wuensche + i]) >= 0 ? Ausweich : 0;
        }

        for (int w = 0; w < Datum.Length; w++)
        {
            Merkmale[w] |= D.IstWochenendeFuer60Km(Datum[w]) ? Wochenende : 0;
        }

        int[] reihenfolge = [.. Enumerable.Range(0, Datum.Length).OrderBy(w => Datum[w])];
        Ordnung = new int[Datum.Length];
        for (int i = 0; i < reihenfolge.Length; i++)
        {
            int w = reihenfolge[i];
            Ordnung[w] = i > 0 && Datum[reihenfolge[i - 1]] == Datum[w] ? Ordnung[reihenfolge[i - 1]] : i;
        }

        Schluesselbreite = N * N;
        Gesperrt = new bool[N * Tage];
        for (int t = 0; t < N; t++)
        {
            foreach (double tag in D.Sperrtage[t])
            {
                int i = DelphiDatum.Trunc(tag) - ErsterTag;
                if (tag == Math.Floor(tag) && i >= 0 && i < Tage)
                {
                    Gesperrt[(t * Tage) + i] = true;
                }
            }
        }

        Koppelart = new byte[N * N * N];
        Koppelziel = new int[N][];
        for (int t = 0; t < N; t++)
        {
            int[] ziel = new int[N];
            foreach ((int a, int b, AuswaertsKoppelTyp art) in D.Auswaertskoppeln[t].Where(k => k.A >= 0 && k.B >= 0))
            {
                byte bits = art switch
                {
                    AuswaertsKoppelTyp.Keiner => 0,
                    AuswaertsKoppelTyp.GleicherTag => 1,
                    AuswaertsKoppelTyp.AndererTag => 2,
                    _ => 3,
                };
                Koppelart[(((t * N) + a) * N) + b] |= bits;
                Koppelart[(((t * N) + b) * N) + a] |= bits;
                ziel[a] = Runden / 2;
                ziel[b] = Runden / 2;
            }

            Koppelziel[t] = D.HatAuswaertsKoppeltermine ? ziel : new int[N];
        }

        KannKoppeln = [.. Enumerable.Range(0, N).Select(t => D.Auswaertskoppeln[t].Length > 0 || Enumerable.Range(D.WunschStart[t], D.WunschStart[t + 1] - D.WunschStart[t]).Any(w => (Merkmale[w] & Koppel) != 0))];
        SollHart = new int[N];
        SollWeich = new int[N];
        Heimziel = new double[N * Runden];
        HeimrechtFehler = new bool[N * N * Runden * 2];
        int[] spieleJe = new int[N];
        for (int s = 0; s < Spiele; s++)
        {
            spieleJe[Heim[s]]++;
            spieleJe[Gast[s]]++;
        }

        MaxSpiele = spieleJe.DefaultIfEmpty(0).Max() + 1;
        SpieleJe = spieleJe;
        for (int t = 0; t < N; t++)
        {
            (SollHart[t], SollWeich[t]) = plan.Koppelsoll(t);
            for (int r = 0; r < Runden; r++)
            {
                double ziel = spieleJe[t] * 0.5 / Runden;
                if (D.HeimspieleRundeEins[t] >= 0)
                {
                    ziel = r % 2 == 0 ? D.HeimspieleRundeEins[t] : N - D.HeimspieleRundeEins[t] - 1;
                }

                Heimziel[(t * Runden) + r] = ziel;
                for (int g = 0; g < N; g++)
                {
                    HeimrechtWert recht = D.HeimrechtGegen[(t * N) + g];
                    bool zielHeim = (r % 2 == 0) != (recht == HeimrechtWert.Runde2);
                    for (int heim = 0; heim < 2; heim++)
                    {
                        HeimrechtFehler[(((((t * N) + g) * Runden) + r) * 2) + heim] = recht != HeimrechtWert.Keins && (heim == 1) != zielHeim;
                    }
                }
            }
        }

        TermineJeRunde = new int[N * Runden][];
        for (int t = 0; t < N; t++)
        {
            for (int r = 0; r < Runden; r++)
            {
                TermineJeRunde[(t * Runden) + r] = [.. Enumerable.Range(D.WunschStart[t], D.WunschStart[t + 1] - D.WunschStart[t]).Where(w => Runde[w] == r && D.WunschInPlanung[w] && (Merkmale[w] & Spielfrei) == 0)];
            }
        }

        ErsteWoche = Woche.DefaultIfEmpty(0).Min();
        Wochen = Woche.DefaultIfEmpty(0).Max() - ErsteWoche + 1;
        TermineJeWoche = new int[N * Wochen][];
        for (int t = 0; t < N; t++)
        {
            ILookup<int, int> jeWoche = Enumerable.Range(0, Runden).SelectMany(r => TermineJeRunde[(t * Runden) + r])
                .Where(w => (Merkmale[w] & (Zweitzeit | AuswaertsZweitzeit)) == 0).ToLookup(w => Woche[w] - ErsteWoche);
            for (int i = 0; i < Wochen; i++)
            {
                TermineJeWoche[(t * Wochen) + i] = [.. jeWoche[i]];
            }
        }

        Auswaertspaare = [.. Enumerable.Range(0, N).SelectMany(t => D.Auswaertskoppeln[t].Where(k => k.A >= 0 && k.B >= 0 && k.Art != AuswaertsKoppelTyp.Keiner)
            .Select(k => new Koppelwunsch(t, k.A, k.B, [.. Enumerable.Range(0, Runden).Select(r => Auswaertsmoeglich(t, k.A, k.B, r))])))
            .Where(k => k.Paare.Any(p => p.Length > 0))];
        Heimpaare = [.. Enumerable.Range(0, N * Runden).Select(i => Heimmoeglich(i / Runden, TermineJeRunde[i])).Where(h => h.Paare.Length > 0)];
        MitVerein = [.. Enumerable.Range(0, N).Select(t => D.Vereinsteams[t].Length > 0)];
        Verbunden = MitVerein.Contains(true) || (D.SpielfreiAmPflichtspieltag && D.Pflichtzeiten.Length > 0);
        FehlendeGleiche = new int[Datum.Length];
        for (int t = 0; t < N; t++)
        {
            for (int w = D.WunschStart[t]; w < D.WunschStart[t + 1] && D.GleicheHeimtageTeams[t].Length > 0; w++)
            {
                FehlendeGleiche[w] = plan.FehlendeGleichzeitigeHeimspiele(t, D.GleicheHeimtageTeams[t], Tag[w]);
            }
        }

        FremdeInHalle = new int[Datum.Length];
        for (int t = 0; t < N; t++)
        {
            for (int w = D.WunschStart[t]; w < D.WunschStart[t + 1]; w++)
            {
                FremdeInHalle[w] = D.Nachbarspiele[t].Count == 0 ? 0 : plan.FremdeInHalle(t, Datum[w], Tag[w], Lokal[w], Halle[w]);
            }
        }

        // Parallele Spiele anderer Staffeln hängen nur von der Mannschaft und der Uhrzeit ab, wenn kein Vereinskamerad mitspielt.
        FremdeParallel = new int[N][];
        for (int t = 0; t < N; t++)
        {
            FremdeParallel[t] = D.Nachbarspiele[t].Count == 0 || MitVerein[t] ? [] : [.. Datum.Select((datum, w) => plan.Parallele(t, datum, Tag[w]))];
        }
    }

    public KernDefinition D { get; }

    public Abkuehlgewichte Gewichte { get; }

    public int N { get; }

    public int Runden { get; }

    public int Spiele { get; }

    public int[] Heim { get; }

    public int[] Gast { get; }

    /// <summary>Holt die Anzahl der gemeldeten Termine; dahinter stehen die der vorgegebenen Spiele ohne Meldung.</summary>
    public int Wunschtermine { get; }

    public double[] Datum { get; }

    public int[] Tag { get; }

    public int[] Runde { get; }

    public int[] Woche { get; }

    public int[] Spielwoche { get; }

    public int[] Parallele { get; }

    public int[] Halle { get; }

    public int[] Lokal { get; }

    public int[] Merkmale { get; }

    /// <summary>Holt je Termin seinen Platz in der zeitlichen Reihenfolge (gleiche Uhrzeit = gleicher Platz).</summary>
    public int[] Ordnung { get; }

    public int Schluesselbreite { get; }

    public int ErsterTag { get; }

    public int Tage { get; }

    public int MaxSpiele { get; }

    public int[] SpieleJe { get; }

    /// <summary>Holt je Spiel seinen vorgegebenen Termin, sonst −1.</summary>
    public int[] Fest { get; }

    public int[] Beweglich { get; }

    public bool[] Gesperrt { get; }

    /// <summary>Holt je Mannschaft und zwei Gastgebern, ob sie dort koppeln will: 1 am selben Tag, 2 an zwei Tagen.</summary>
    public byte[] Koppelart { get; }

    public int[][] Koppelziel { get; }

    public bool[] KannKoppeln { get; }

    public int[] SollHart { get; }

    public int[] SollWeich { get; }

    public double[] Heimziel { get; }

    public bool[] HeimrechtFehler { get; }

    public int[][] TermineJeRunde { get; }

    public int ErsteWoche { get; }

    public int Wochen { get; }

    /// <summary>Holt je Mannschaft und Woche ihre Heimtermine ohne die Zweitzeiten der Koppeln.</summary>
    public int[][] TermineJeWoche { get; }

    /// <summary>Holt die gewünschten Auswärtskoppeln mit den Terminpaaren je Runde, an denen sie möglich sind.</summary>
    public Koppelwunsch[] Auswaertspaare { get; }

    /// <summary>Holt je Mannschaft und Runde mit Heimkoppelwunsch die Paare ihrer Termine, an denen sie erfüllt ist.</summary>
    public (int Team, (int Erster, int Zweiter)[] Paare)[] Heimpaare { get; }

    public bool[] MitVerein { get; }

    /// <summary>Holt einen Wert, der angibt, ob die Verstöße einer Mannschaft auch an den Spielen anderer hängen.</summary>
    public bool Verbunden { get; }

    public int[] FehlendeGleiche { get; }

    public int[] FremdeInHalle { get; }

    public int[][] FremdeParallel { get; }

    /// <summary>Nimmt einem Plan seine ungültigen Termine und setzt die vorgegebenen Spiele.</summary>
    /// <param name="plan">Der Plan.</param>
    /// <returns>Derselbe Plan.</returns>
    public static KernPlan Bereinigt(KernPlan plan)
    {
        plan.UngueltigeTermineEntfernen();
        plan.VorgegebeneSpieleSetzen();
        return plan;
    }

    /// <summary>Der Spielplan zu einer Belegung der Termine.</summary>
    /// <param name="termine">Je Spiel sein Termin, −1 = keiner.</param>
    /// <returns>Die Spiele.</returns>
    public List<Spiel> Plan(int[] termine) => [.. termine.Take(Spiele).Select((w, s) =>
        new Spiel(w >= 0 ? DelphiDatum.ZuDateTime(Datum[w]) : null, D.Name[Heim[s]], D.Name[Gast[s]], string.Empty))];

    private static int Merkmal(Wunschterminoptionen o)
    {
        int m = Terminoptionen.IstKoppel(o) ? Koppel : 0;
        m |= Terminoptionen.IstKoppelHart(o) ? Hart : 0;
        m |= Terminoptionen.Hat(o, Wunschterminoptionen.DoppelMoeglich | Wunschterminoptionen.KoppelMoeglich) ? 0 : (m & Koppel) * Gewuenscht;
        m |= Terminoptionen.IstKoppelAmTag(o) ? AmTag : 0;
        m |= Terminoptionen.Hat(o, Wunschterminoptionen.KoppelZweitzeit) ? Zweitzeit : 0;
        return m | (Terminoptionen.Hat(o, Wunschterminoptionen.AuswaertsKoppelZweitzeit) ? AuswaertsZweitzeit : 0);
    }

    private (int Erster, int Zweiter)[] Auswaertsmoeglich(int t, int a, int b, int runde)
    {
        int art = Koppelart[(((t * N) + a) * N) + b];
        var paare = new List<(int Erster, int Zweiter)>();
        foreach (int x in TermineJeRunde[(a * Runden) + runde])
        {
            foreach (int y in TermineJeRunde[(b * Runden) + runde])
            {
                int abstand = Math.Abs(Tag[x] - Tag[y]);
                bool geht = abstand switch
                {
                    0 => (art & 1) != 0 && Math.Abs(Datum[x] - Datum[y]) >= DelphiDatum.MinGameDistance,
                    1 => (art & 2) != 0,
                    _ => false,
                };
                if (geht && !Gesperrt[(t * Tage) + Tag[x] - ErsterTag] && !Gesperrt[(t * Tage) + Tag[y] - ErsterTag])
                {
                    paare.Add((x, y));
                }
            }
        }

        return [.. paare];
    }

    private (int Team, (int Erster, int Zweiter)[] Paare) Heimmoeglich(int t, int[] termine)
    {
        var paare = new List<(int Erster, int Zweiter)>();
        foreach (int x in termine.Where(w => (Merkmale[w] & Gewuenscht) != 0))
        {
            foreach (int y in termine.Where(w => (Merkmale[w] & Koppel) != 0 && Ordnung[w] > Ordnung[x]))
            {
                int abstand = Tag[y] - Tag[x];
                bool amTag = D.Korrekturen.HeimkoppelNurAmSelbenTag && (Merkmale[x] & AmTag) != 0;
                if ((abstand == 0 && Datum[y] - Datum[x] >= DelphiDatum.MinGameDistance) || (abstand == 1 && !amTag))
                {
                    paare.Add((x, y));
                }
            }
        }

        return (t, [.. paare]);
    }

    /// <summary>Eine gewünschte Auswärtskoppel.</summary>
    /// <param name="Team">Die Mannschaft, die reist.</param>
    /// <param name="A">Der eine Gastgeber.</param>
    /// <param name="B">Der andere.</param>
    /// <param name="Paare">Je Runde die Termine bei A und B, an denen sie möglich ist.</param>
    internal sealed record Koppelwunsch(int Team, int A, int B, (int Erster, int Zweiter)[][] Paare);
}
