// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Kern;

/// <summary>
/// Ein Plan, der langsam „abkühlt“ (Simulated Annealing; Peter, 23.12.2026: „Hier müssen wir genau so suchen wie der Meinl“): Zufällige
/// Züge ändern ein bis wenige Spiele; bessere gelten immer, schlechtere um so seltener, je kälter es ist. Gezählt werden nur die
/// Mannschaften, die ein Zug betrifft, und nur, bis feststeht, dass er nicht gilt.
/// </summary>
internal sealed class Abkuehlkette
{
    /// <summary>So viel wiegt ein Spiel ohne Termin.</summary>
    private const int Offen = 1000;

    /// <summary>So viel wiegt ein Spiel zur Zweitzeit einer Koppel ohne das andere.</summary>
    private const int NichtErlaubt = 200;

    /// <summary>So viele Spiele darf ein Zug höchstens ändern.</summary>
    private const int Hoechstens = 40;

    /// <summary>
    /// Einer von so vielen Zügen legt beide Spiele einer Koppel zugleich (Peter, 29.12.2026): Einzeln verlegt, zählt ein Spiel erst als
    /// Verstoß, bevor das andere dazukommt; in Klassen mit vielen Koppeln kam die Suche so nicht vom Fleck.
    /// </summary>
    private const int JederPaarzug = 5;

    private readonly KernPlan plan;
    private readonly KernDefinition d;
    private readonly Abkuehlgewichte gewichte;
    private readonly Random zufall;
    private readonly int[] beweglich;
    private readonly (int Spiel, int Wunsch, int Zweites, int ZweiterWunsch)[] auswaertspaare;
    private readonly (int Heim, int Wunsch, int ZweiterWunsch)[] heimpaare;
    private readonly int zeilen;
    private readonly int[] werte;
    private readonly int[] neue;
    private readonly int[] gewicht;
    private readonly bool koppeln;
    private readonly int[] lasten;
    private readonly int[] neueLasten;
    private readonly bool vereinsintern;
    private readonly (int Spiel, int Wunsch)[] zurueck = new (int Spiel, int Wunsch)[Hoechstens + 8];
    private readonly int[] betroffen;
    private readonly int[] mitVerein;
    private readonly int[] alle;
    private readonly bool[] dabei;

    /// <summary>Verstöße je Rang (Pflicht, Wünsche, Vorgaben, Feinschliff mit Gewicht), dahinter die nicht erlaubten Spiele.</summary>
    private readonly long[] raenge = new long[5];

    private int gehalten = -1;
    private int zurueckAnzahl;
    private int betroffenAnzahl;
    private int mitVereinAnzahl;
    private int offene;
    private int amAnfang;
    private int ungleich;
    private int ohneSchluss;

    /// <summary>Initialisiert die Kette mit dem Stand eines Plans.</summary>
    /// <param name="plan">Der Plan (gehört ab jetzt der Kette).</param>
    /// <param name="gewichte">Die Gewichte.</param>
    /// <param name="startwert">Startwert der Zufallszahlen.</param>
    public Abkuehlkette(KernPlan plan, Abkuehlgewichte gewichte, int startwert)
    {
        this.plan = plan;
        this.gewichte = gewichte;
        d = plan.D;
        zufall = new Random(startwert);
        plan.UngueltigeTermineEntfernen();
        plan.VorgegebeneSpieleSetzen();
        beweglich = [.. Enumerable.Range(0, plan.AnzahlErlaubt).Where(s => !plan.Fest[s] && !plan.NichtNotwendig[s])];
        koppeln = d.HatKoppeltermine || d.HatAuswaertsKoppeltermine;
        bool paare = koppeln && Abkuehlsuche.IstNeu(gewichte.WieMeinl);
        auswaertspaare = paare ? Auswaertspaare() : [];
        heimpaare = paare ? Heimpaare() : [];
        lasten = new int[d.N];
        neueLasten = new int[d.N];
        vereinsintern = gewichte.GewichtVereinsintern > 0 && d.GleicherVerein.Contains(true);
        zeilen = gewichte.Kriterien.Length + 1;
        werte = new int[zeilen * d.N];
        neue = new int[zeilen * d.N];
        gewicht = [NichtErlaubt, .. gewichte.Gewichte];
        betroffen = new int[d.N];
        mitVerein = new int[d.N];
        alle = [.. Enumerable.Range(0, d.N)];
        dabei = new bool[d.N];
        Bester = new Loesung(plan.AnzahlErlaubt);
        NeuZaehlen();
        BesterWert = long.MaxValue;
        BestenPruefen();
    }

    /// <summary>Holt den Wert des jetzigen Plans mit Gewichten (kleiner ist besser).</summary>
    public int Wert { get; private set; }

    /// <summary>Holt den Rangwert des besten Plans: zuerst fehlende Spiele, dann Pflicht, Wünsche, Vorgaben und der Feinschliff.</summary>
    public long BesterWert { get; private set; }

    /// <summary>Holt den besten Plan.</summary>
    public Loesung Bester { get; }

    /// <summary>Holt, wie viele Pläne die Kette bewertet hat.</summary>
    public long Plaene { get; private set; }

    /// <summary>Der Teil eines Rangwerts vor dem Feinschliff: fehlende Spiele, Pflicht, Wünsche und Vorgaben.</summary>
    /// <param name="rangwert">Der Rangwert.</param>
    /// <returns>Der Teil; kleiner ist besser.</returns>
    public static long Vorrang(long rangwert) => rangwert / 1_000_000L;

    /// <summary>Macht mit einem Plan weiter; der eigene beste Plan bleibt.</summary>
    /// <param name="stand">Der Plan.</param>
    public void Uebernehmen(Loesung stand)
    {
        plan.LoesungUebernehmen(stand);
        foreach (int s in beweglich)
        {
            plan.DatumLeeren(s);
        }

        foreach (int s in beweglich)
        {
            Roh(s, stand.Wunsch[s]);
        }

        NeuZaehlen();
        BestenPruefen();
    }

    /// <summary>Wiegt Verstöße bei Pflicht, Wünschen und Vorgaben mehr oder weniger.</summary>
    /// <param name="faktor">So oft das übliche Gewicht.</param>
    public void Strenge(double faktor)
    {
        for (int i = 0; i < gewichte.Raenge.Length; i++)
        {
            if (gewichte.Raenge[i] != 3)
            {
                gewicht[i + 1] = (int)Math.Round(gewichte.Gewichte[i] * faktor);
            }
        }

        NeuZaehlen();
    }

    /// <summary>Vergisst den besten Plan (der jetzige gilt als bester).</summary>
    public void BestenVergessen()
    {
        BesterWert = long.MaxValue;
        BestenPruefen();
    }

    /// <summary>Macht Züge bei fester Temperatur.</summary>
    /// <param name="temperatur">Die Temperatur in Tagen zu langer Pause.</param>
    /// <param name="versuche">So viele Züge.</param>
    public void Rechnen(double temperatur, int versuche)
    {
        for (int i = 0; i < versuche; i++)
        {
            zurueckAnzahl = 0;
            if (!Zug())
            {
                Ruecknehmen();
                continue;
            }

            Plaene++;
            BetroffeneSammeln();
            Sortieren();
            double grenze = Wert - (temperatur * Math.Log(1.0 - zufall.NextDouble()));
            if (!Bewerten(grenze))
            {
                Ruecknehmen();
                Sortieren();
            }
        }
    }

    // Die Vorgaben brauchen vier Stellen: Lange Serien zählen darin bis zu 50 (Stufeneinteilung.Vorgabengewicht).
    private static long Rangwert(int offen, long[] r) => ((offen + r[4]) * 10_000_000_000_000_000L) + (r[0] * 10_000_000_000_000L) + (r[1] * 10_000_000_000L) + (r[2] * 1_000_000L) + r[3];

    private void Sortieren()
    {
        for (int i = 0; i < betroffenAnzahl; i++)
        {
            plan.Sortieren(betroffen[i]);
        }
    }

    private void Roh(int s, int wunsch)
    {
        if (wunsch < 0)
        {
            plan.DatumLeeren(s);
        }
        else
        {
            plan.SetzeDatum(s, d.WunschDatum[wunsch], d.WunschOptionen[wunsch], d.WunschParallele[wunsch], false, false, wunsch);
        }
    }

    private void Setzen(int s, int wunsch)
    {
        zurueck[zurueckAnzahl++] = (s, plan.Wunsch[s]);
        Roh(s, wunsch);
    }

    private void Ruecknehmen()
    {
        for (int i = zurueckAnzahl - 1; i >= 0; i--)
        {
            Roh(zurueck[i].Spiel, -1);
        }

        for (int i = zurueckAnzahl - 1; i >= 0; i--)
        {
            if (ErsteAenderung(i))
            {
                Roh(zurueck[i].Spiel, zurueck[i].Wunsch);
            }
        }
    }

    private bool ErsteAenderung(int i)
    {
        for (int j = 0; j < i; j++)
        {
            if (zurueck[j].Spiel == zurueck[i].Spiel)
            {
                return false;
            }
        }

        return true;
    }

    private bool Zug()
    {
        if (auswaertspaare.Length + heimpaare.Length > 0 && zufall.Next(JederPaarzug) == 0)
        {
            return Paarzug();
        }

        int s = beweglich[zufall.Next(beweglich.Length)];
        if (plan.Datum[s] != 0.0 && zufall.Next(4) == 0)
        {
            return HeimrechtTauschen(s);
        }

        int heim = plan.Heim[s];
        int anzahl = d.WunschStart[heim + 1] - d.WunschStart[heim];
        if (anzahl == 0)
        {
            return false;
        }

        int wunsch = d.WunschStart[heim] + zufall.Next(anzahl);
        return wunsch != plan.Wunsch[s] && d.WunschInPlanung[wunsch] && (plan.Datum[s] == 0.0 || d.WunschRunde[wunsch] == plan.Runde[s]) && Verlegen(s, wunsch, 2);
    }

    /// <summary>Die Terminpaare, an denen ein Gast seine Auswärtskoppel hat, mit den beiden Spielen.</summary>
    private (int Spiel, int Wunsch, int Zweites, int ZweiterWunsch)[] Auswaertspaare()
    {
        var paare = new List<(int Spiel, int Wunsch, int Zweites, int ZweiterWunsch)>();
        for (int gast = 0; gast < d.N; gast++)
        {
            foreach ((int a, int b, _) in d.Auswaertskoppeln[gast].Where(k => k.A >= 0 && k.B >= 0))
            {
                foreach (int s in d.Paarung[(a * d.N) + gast].Intersect(beweglich))
                {
                    foreach (int q in d.Paarung[(b * d.N) + gast].Intersect(beweglich))
                    {
                        paare.AddRange(Terminpaare(a, b, (v, w) => plan.GueltigesAuswaertsKoppelDatum(gast, d.WunschDatum[v], d.WunschDatum[w], a, b))
                            .Select(p => (s, p.Wunsch, q, p.ZweiterWunsch)));
                    }
                }
            }
        }

        // Der spätere Termin gilt oft nur, wenn der frühere schon belegt ist.
        return [.. paare.Select(p => d.WunschDatum[p.Wunsch] <= d.WunschDatum[p.ZweiterWunsch] ? p : (p.Zweites, p.ZweiterWunsch, p.Spiel, p.Wunsch))];
    }

    /// <summary>Die Terminpaare, an denen ein Gastgeber zwei Heimspiele an einem Tag haben kann.</summary>
    private (int Heim, int Wunsch, int ZweiterWunsch)[] Heimpaare() => [.. Enumerable.Range(0, d.N).SelectMany(t => Terminpaare(t, t, (v, w) =>
        d.WunschTag[v] == d.WunschTag[w] && d.WunschDatum[w] - d.WunschDatum[v] >= DelphiDatum.MinGameDistance
        && Terminoptionen.IstKoppel(d.WunschOptionen[v]) && Terminoptionen.IstKoppel(d.WunschOptionen[w])).Select(p => (t, p.Wunsch, p.ZweiterWunsch)))];

    private IEnumerable<(int Wunsch, int ZweiterWunsch)> Terminpaare(int a, int b, Func<int, int, bool> passt) =>
        from v in Enumerable.Range(d.WunschStart[a], d.WunschStart[a + 1] - d.WunschStart[a])
        where d.WunschInPlanung[v]
        from w in Enumerable.Range(d.WunschStart[b], d.WunschStart[b + 1] - d.WunschStart[b])
        where v != w && d.WunschInPlanung[w] && d.WunschRunde[v] == d.WunschRunde[w] && passt(v, w)
        select (v, w);

    /// <summary>Legt beide Spiele einer Koppel auf ein Terminpaar.</summary>
    private bool Paarzug()
    {
        int nummer = zufall.Next(auswaertspaare.Length + heimpaare.Length);
        (int s, int wunsch, int q, int zweiter) = nummer < auswaertspaare.Length ? auswaertspaare[nummer] : Heimspiele(heimpaare[nummer - auswaertspaare.Length]);
        if (s < 0 || q < 0 || s == q || (plan.Wunsch[s] == wunsch && plan.Wunsch[q] == zweiter) || !Hinlegen(s, wunsch))
        {
            return false;
        }

        gehalten = s;
        bool gelungen = zurueckAnzahl <= Hoechstens / 2 && Hinlegen(q, zweiter);
        gehalten = -1;
        return gelungen;
    }

    /// <summary>Zwei Heimspiele für ein Terminpaar; was dort schon liegt, bleibt meist.</summary>
    private (int Spiel, int Wunsch, int Zweites, int ZweiterWunsch) Heimspiele((int Heim, int Wunsch, int ZweiterWunsch) paar)
    {
        int Eines(int wunsch) => plan.WunschSpiel[wunsch] is >= 0 and int da && zufall.Next(4) != 0 ? da : Heimspiel(paar.Heim);
        return (Eines(paar.Wunsch), paar.Wunsch, Eines(paar.ZweiterWunsch), paar.ZweiterWunsch);
    }

    /// <summary>Ein bewegliches Heimspiel einer Mannschaft, oder −1.</summary>
    private int Heimspiel(int heim)
    {
        for (int i = 0; i < 4 * d.N; i++)
        {
            int s = beweglich[zufall.Next(beweglich.Length)];
            if (plan.Heim[s] == heim)
            {
                return s;
            }
        }

        return -1;
    }

    /// <summary>Legt ein Spiel auf einen Termin, auch in der anderen Runde; dann wechselt das Rückspiel mit.</summary>
    private bool Hinlegen(int s, int wunsch)
    {
        if (plan.Wunsch[s] == wunsch)
        {
            return true;
        }

        int runde = plan.Runde[s];
        if (plan.Fest[s] || plan.Datum[s] == 0.0 || runde == d.WunschRunde[wunsch])
        {
            return !plan.Fest[s] && Verlegen(s, wunsch, 1);
        }

        int tag = plan.Tag[s];
        int[] gegen = d.Paarung[(plan.Gast[s] * d.N) + plan.Heim[s]];
        if (gegen.Length == 0 || plan.Fest[gegen[0]] || gegen[0] == gehalten)
        {
            return false;
        }

        int q = gegen[0];
        Setzen(q, -1);
        Setzen(s, -1);
        if (!Verlegen(s, wunsch, 1))
        {
            return false;
        }

        int frei = Nahe(q, runde, tag);
        if (frei >= 0)
        {
            Setzen(q, frei);
        }

        return frei >= 0;
    }

    /// <summary>Hin- und Rückspiel tauschen das Heimrecht: Beide wechseln die Runde.</summary>
    private bool HeimrechtTauschen(int s)
    {
        int[] gegen = d.Paarung[(plan.Gast[s] * d.N) + plan.Heim[s]];
        if (gegen.Length == 0)
        {
            return false;
        }

        int q = gegen[zufall.Next(gegen.Length)];
        int rundeS = plan.Runde[s];
        int rundeQ = plan.Runde[q];
        if (plan.Fest[q] || plan.Datum[q] == 0.0 || rundeS == rundeQ)
        {
            return false;
        }

        int tagS = plan.Tag[s];
        int tagQ = plan.Tag[q];
        Setzen(s, -1);
        Setzen(q, -1);
        int wunsch = Nahe(s, rundeQ, tagQ);
        if (wunsch < 0)
        {
            return false;
        }

        Setzen(s, wunsch);
        wunsch = Nahe(q, rundeS, tagS);
        if (wunsch < 0)
        {
            return false;
        }

        Setzen(q, wunsch);
        return true;
    }

    /// <summary>Legt ein Spiel auf einen Wunschtermin; Spiele, die im Weg sind, bekommen einen anderen Termin.</summary>
    private bool Verlegen(int s, int wunsch, int tiefe)
    {
        int alt = plan.Wunsch[s];
        Setzen(s, -1);
        Span<(int Spiel, int Runde, int Wunsch)> weg = stackalloc (int Spiel, int Runde, int Wunsch)[4];
        int anzahl = 0;
        if (plan.WunschSpiel[wunsch] >= 0 || !plan.TerminIstGueltig(wunsch, s, s, false))
        {
            if (!ImWeg(s, wunsch, weg, ref anzahl))
            {
                return false;
            }

            for (int i = 0; i < anzahl; i++)
            {
                Setzen(weg[i].Spiel, -1);
            }

            if (!plan.TerminIstGueltig(wunsch, s, s, false))
            {
                return false;
            }
        }

        Setzen(s, wunsch);
        for (int i = 0; i < anzahl; i++)
        {
            (int spiel, int runde, int bisher) = weg[i];
            if (alt >= 0 && plan.Heim[spiel] == plan.Heim[s] && plan.WunschSpiel[alt] < 0 && d.WunschRunde[alt] == runde && zufall.Next(2) == 0
                && plan.TerminIstGueltig(alt, spiel, spiel, false))
            {
                Setzen(spiel, alt);
                continue;
            }

            int neu = Zufallstermin(spiel, runde, bisher);
            if (neu >= 0)
            {
                Setzen(spiel, neu);
                continue;
            }

            int heim = plan.Heim[spiel];
            neu = d.WunschStart[heim] + zufall.Next(d.WunschStart[heim + 1] - d.WunschStart[heim]);
            if (tiefe == 0 || zurueckAnzahl > Hoechstens - 10 || neu == bisher || !d.WunschInPlanung[neu] || d.WunschRunde[neu] != runde || !Verlegen(spiel, neu, tiefe - 1))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Die Spiele, die einem Termin im Weg sind: das Spiel darauf und die Spiele beider Mannschaften am selben Tag.</summary>
    private bool ImWeg(int s, int wunsch, Span<(int Spiel, int Runde, int Wunsch)> weg, ref int anzahl)
    {
        if (plan.WunschSpiel[wunsch] >= 0 && !Dazu(plan.WunschSpiel[wunsch], weg, ref anzahl))
        {
            return false;
        }

        int tag = d.WunschTag[wunsch];
        for (int seite = 0; seite < 2; seite++)
        {
            int t = seite == 0 ? plan.Heim[s] : plan.Gast[s];
            for (int i = 0; i < plan.SpieleAnzahl[t]; i++)
            {
                int q = plan.Spiele[t][i];
                if (plan.Tag[q] == tag && q != s && plan.Datum[q] != 0.0 && !Dazu(q, weg, ref anzahl))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private bool Dazu(int q, Span<(int Spiel, int Runde, int Wunsch)> weg, ref int anzahl)
    {
        for (int i = 0; i < anzahl; i++)
        {
            if (weg[i].Spiel == q)
            {
                return true;
            }
        }

        if (anzahl == weg.Length || plan.Fest[q] || q == gehalten)
        {
            return false;
        }

        weg[anzahl++] = (q, plan.Runde[q], plan.Wunsch[q]);
        return true;
    }

    private bool Frei(int s, int wunsch, int runde) =>
        plan.WunschSpiel[wunsch] < 0 && d.WunschInPlanung[wunsch] && d.WunschRunde[wunsch] == runde && plan.TerminIstGueltig(wunsch, s, s, false);

    private int Zufallstermin(int s, int runde, int nicht)
    {
        int heim = plan.Heim[s];
        int anzahl = d.WunschStart[heim + 1] - d.WunschStart[heim];
        for (int i = 0; i < 12; i++)
        {
            int wunsch = d.WunschStart[heim] + zufall.Next(anzahl);
            if (wunsch != nicht && Frei(s, wunsch, runde))
            {
                return wunsch;
            }
        }

        return -1;
    }

    /// <summary>Ein freier Termin in der Runde, meist in der Nähe des Tags.</summary>
    private int Nahe(int s, int runde, int tag)
    {
        int heim = plan.Heim[s];
        if (d.WunschStart[heim + 1] == d.WunschStart[heim])
        {
            return -1;
        }

        if (zufall.Next(3) == 0)
        {
            return Zufallstermin(s, runde, -1);
        }

        int ziel = tag + zufall.Next(15) - 7;
        int bester = -1;
        int abstand = int.MaxValue;
        for (int w = d.WunschStart[heim]; w < d.WunschStart[heim + 1]; w++)
        {
            int a = Math.Abs(d.WunschTag[w] - ziel);
            if (a < abstand && Frei(s, w, runde))
            {
                abstand = a;
                bester = w;
            }
        }

        return bester;
    }

    private void BetroffeneSammeln()
    {
        betroffenAnzahl = 0;
        for (int i = 0; i < zurueckAnzahl; i++)
        {
            Aufnehmen(plan.Heim[zurueck[i].Spiel]);
            Aufnehmen(plan.Gast[zurueck[i].Spiel]);
        }

        Array.Copy(betroffen, mitVerein, betroffenAnzahl);
        mitVereinAnzahl = betroffenAnzahl;
        for (int i = 0; i < betroffenAnzahl; i++)
        {
            foreach (int v in d.Vereinsteams[betroffen[i]])
            {
                if (!dabei[v])
                {
                    dabei[v] = true;
                    mitVerein[mitVereinAnzahl++] = v;
                }
            }
        }

        for (int i = 0; i < mitVereinAnzahl; i++)
        {
            dabei[mitVerein[i]] = false;
        }
    }

    private void Aufnehmen(int t)
    {
        if (!dabei[t])
        {
            dabei[t] = true;
            betroffen[betroffenAnzahl++] = t;
        }
    }

    /// <summary>Die Mannschaften, deren Verstöße in einer Zeile der Zug ändern kann (Halle und parallele Spiele: auch die des Vereins).</summary>
    private ReadOnlySpan<int> Betroffene(int zeile)
    {
        if (zeile == 0)
        {
            return betroffen.AsSpan(0, betroffenAnzahl);
        }

        return gewichte.Kriterien[zeile - 1] switch
        {
            Kostenkriterium.Hallenbelegung or Kostenkriterium.ParalleleSpiele or Kostenkriterium.GleicheHeimtermine => mitVerein.AsSpan(0, mitVereinAnzahl),
            Kostenkriterium.Pflichtspieltage when d.SpielfreiAmPflichtspieltag => alle,
            _ => betroffen.AsSpan(0, betroffenAnzahl),
        };
    }

    /// <summary>Zählt eine Zeile einer Mannschaft: 0 = Spiele ohne ihre Koppel, sonst ein Kriterium.</summary>
    private int Zaehlen(int zeile, int t)
    {
        if (zeile == 0)
        {
            return koppeln ? plan.OhneKoppel(t) : 0;
        }

        Kostenkriterium k = gewichte.Kriterien[zeile - 1];
        if (zeile - 1 == gewichte.ZeileWiederholt)
        {
            return Math.Max(0, plan.Verstoesse(t, k) - 1);
        }

        return k == Kostenkriterium.DreiTageAbstand && gewichte.EngeNachTagen ? plan.DichteTage(t) : plan.Verstoesse(t, k);
    }

    private int Gewicht(int zeile) => gewicht[zeile];

    /// <summary>Bewertet den Zug und übernimmt ihn, wenn der Plan nicht über die Grenze kommt; bricht ab, sobald das feststeht.</summary>
    private bool Bewerten(double grenze)
    {
        int wert = Wert;
        int neuOffen = offene;
        for (int i = 0; i < zurueckAnzahl; i++)
        {
            if (ErsteAenderung(i))
            {
                neuOffen += (plan.Datum[zurueck[i].Spiel] == 0.0 ? 1 : 0) - (zurueck[i].Wunsch < 0 ? 1 : 0);
            }
        }

        wert += Offen * (neuOffen - offene);
        for (int zeile = koppeln ? 0 : 1; zeile < zeilen; zeile++)
        {
            int summe = 0;
            foreach (int t in Betroffene(zeile))
            {
                summe += werte[(zeile * d.N) + t];
            }

            wert -= summe * Gewicht(zeile);
        }

        int neuAmAnfang = vereinsintern ? plan.TeamsNichtAmAnfang() : 0;
        wert += (neuAmAnfang - amAnfang) * gewichte.GewichtVereinsintern;
        int neuOhneSchluss = Schlusswert();
        wert += neuOhneSchluss - ohneSchluss;
        for (int zeile = koppeln ? 0 : 1; zeile < zeilen; zeile++)
        {
            if (wert > grenze)
            {
                return false;
            }

            int summe = 0;
            foreach (int t in Betroffene(zeile))
            {
                int anzahl = Zaehlen(zeile, t);
                neue[(zeile * d.N) + t] = anzahl;
                summe += anzahl;
            }

            wert += summe * Gewicht(zeile);
        }

        int neuUngleich = gewichte.Gerecht ? NeueUngleichheit() : 0;
        wert += neuUngleich - ungleich;
        if (wert > grenze)
        {
            return false;
        }

        raenge[3] += neuUngleich - ungleich;
        ungleich = neuUngleich;
        Array.Copy(neueLasten, lasten, d.N);
        for (int zeile = koppeln ? 0 : 1; zeile < zeilen; zeile++)
        {
            int rang = zeile == 0 ? 4 : gewichte.Raenge[zeile - 1];
            int faktor = Rangfaktor(zeile);
            foreach (int t in Betroffene(zeile))
            {
                int platz = (zeile * d.N) + t;
                raenge[rang] += (neue[platz] - werte[platz]) * faktor;
                werte[platz] = neue[platz];
            }
        }

        if (vereinsintern)
        {
            raenge[gewichte.RangVereinsintern] += (neuAmAnfang - amAnfang) * (gewichte.RangVereinsintern == 3 ? gewichte.GewichtVereinsintern : 1);
            amAnfang = neuAmAnfang;
        }

        raenge[3] += neuOhneSchluss - ohneSchluss;
        ohneSchluss = neuOhneSchluss;
        offene = neuOffen;
        Wert = wert;
        BestenPruefen();
        return true;
    }

    /// <summary>Wie viel ein Verstoß dieser Zeile in seinem Rang zählt.</summary>
    private int Rangfaktor(int zeile)
    {
        if (zeile == 0)
        {
            return 1;
        }

        return gewichte.Raenge[zeile - 1] == 3 ? Gewicht(zeile) : gewichte.Vorgabengewichte[zeile - 1];
    }

    /// <summary>Der Zuschlag für die Verteilung auf die Mannschaften nach dem Zug (<see cref="Gerechtigkeit"/>).</summary>
    private int NeueUngleichheit()
    {
        Array.Copy(lasten, neueLasten, d.N);
        for (int zeile = 1; zeile < zeilen; zeile++)
        {
            int last = gewichte.Lasten[zeile - 1];
            if (last == 0)
            {
                continue;
            }

            foreach (int t in Betroffene(zeile))
            {
                int platz = (zeile * d.N) + t;
                neueLasten[t] += (neue[platz] - werte[platz]) * last;
            }
        }

        return Gerechtigkeit.Zuschlag(neueLasten, gewichte.WieMeinl);
    }

    /// <summary>Was der letzte Spieltag nach der Wertung des Meinl-Generators kostet (er zählt für die ganze Staffel), sonst 0.</summary>
    private int Schlusswert() => gewichte.WieMeinl ? plan.OhneSchlussspiel() * Meinlwertung.Preis(Kostenkriterium.LetzterSpieltagLaenge) : 0;

    private void BestenPruefen()
    {
        long rang = Rangwert(offene, raenge);
        if (rang < BesterWert)
        {
            BesterWert = rang;
            plan.Merken();
            plan.LoesungSchreiben(Bester);
        }
    }

    private void NeuZaehlen()
    {
        plan.Sortieren();
        Array.Clear(raenge);
        Array.Clear(lasten);
        offene = beweglich.Count(s => plan.Datum[s] == 0.0);
        amAnfang = vereinsintern ? plan.TeamsNichtAmAnfang() : 0;
        raenge[gewichte.RangVereinsintern] = amAnfang * (gewichte.RangVereinsintern == 3 ? gewichte.GewichtVereinsintern : 1);
        Wert = (Offen * offene) + (amAnfang * gewichte.GewichtVereinsintern);
        for (int zeile = 0; zeile < zeilen; zeile++)
        {
            int rang = zeile == 0 ? 4 : gewichte.Raenge[zeile - 1];
            for (int t = 0; t < d.N; t++)
            {
                int anzahl = Zaehlen(zeile, t);
                werte[(zeile * d.N) + t] = anzahl;
                Wert += anzahl * Gewicht(zeile);
                raenge[rang] += anzahl * Rangfaktor(zeile);
                lasten[t] += zeile == 0 ? 0 : anzahl * gewichte.Lasten[zeile - 1];
            }
        }

        ungleich = gewichte.Gerecht ? Gerechtigkeit.Zuschlag(lasten, gewichte.WieMeinl) : 0;
        ohneSchluss = Schlusswert();
        Wert += ungleich + ohneSchluss;
        raenge[3] += ungleich + ohneSchluss;
    }
}
