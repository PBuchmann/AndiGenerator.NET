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

    private readonly KernPlan plan;
    private readonly KernDefinition d;
    private readonly Abkuehlgewichte gewichte;
    private readonly Random zufall;
    private readonly int[] beweglich;
    private readonly int zeilen;
    private readonly int[] werte;
    private readonly int[] neue;
    private readonly int[] gewicht;
    private readonly bool koppeln;
    private readonly bool paare;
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

    private int zurueckAnzahl;
    private int betroffenAnzahl;
    private int mitVereinAnzahl;
    private int offene;
    private int amAnfang;
    private int ungleich;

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
        paare = koppeln && Suchversuch.Zuege;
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

    /// <summary>
    /// Der Teil eines Rangwerts, der streng vorgeht: fehlende Spiele, Pflicht und Wünsche. Mindestabstand und Serien gehören nicht mehr
    /// dazu (25.12.2026): Sonst begann jede Kette bei den wenigen Plänen des Lösers mit gleich vielen und kam dort nicht weg.
    /// </summary>
    /// <param name="rangwert">Der Rangwert.</param>
    /// <returns>Der Teil; kleiner ist besser.</returns>
    public static long Vorrang(long rangwert) => rangwert / (Suchversuch.Locker ? 1_000_000_000L : 1_000_000L);

    /// <summary>Macht mit dem Plan einer anderen Kette weiter; der eigene beste Plan bleibt.</summary>
    /// <param name="andere">Die andere Kette (rechnet gerade nicht).</param>
    public void Uebernehmen(Abkuehlkette andere)
    {
        var stand = new Loesung(plan.AnzahlErlaubt);
        andere.plan.Merken();
        andere.plan.LoesungSchreiben(stand);
        Uebernehmen(stand);
    }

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

    /// <summary>Wiegt Verstöße bei Pflicht und Wünschen mehr oder weniger.</summary>
    /// <param name="faktor">So oft das übliche Gewicht.</param>
    public void Strenge(double faktor)
    {
        for (int i = 0; i < gewichte.Raenge.Length; i++)
        {
            if (gewichte.Raenge[i] != 3 && !(Suchversuch.Locker && gewichte.Raenge[i] == 2))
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

    private static long Rangwert(int offen, long[] r) => ((offen + r[4]) * 1_000_000_000_000_000L) + (r[0] * 1_000_000_000_000L) + (r[1] * 1_000_000_000L) + (r[2] * 1_000_000L) + r[3];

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
        if (paare && zufall.Next(8) == 0)
        {
            return PaarVerlegen();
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

    /// <summary>
    /// Zwei Spiele einer Mannschaft kommen gemeinsam auf einen Tag (25.12.2026): zwei gemeldete Auswärtsgegner oder zwei Heimspiele.
    /// Einzeln verlegt löst sich eine Koppel unterwegs auf, und der Zug gilt fast nie.
    /// </summary>
    private bool PaarVerlegen()
    {
        int t = zufall.Next(d.N);
        (int s, int q) = d.Auswaertskoppeln[t].Length > 0 && zufall.Next(2) == 0 ? Auswaertspaar(t) : Heimpaar(t);
        if (s < 0 || q < 0 || plan.Fest[s] || plan.Fest[q] || plan.Datum[s] == 0.0 || plan.Datum[q] == 0.0)
        {
            return false;
        }

        int runde = plan.Runde[s];
        if (plan.Runde[q] != runde && (!HeimrechtTauschen(q) || plan.Runde[q] != runde || plan.Datum[s] == 0.0 || plan.Runde[s] != runde))
        {
            return false;
        }

        int heim = plan.Heim[s];
        int erster = d.WunschStart[heim] + zufall.Next(d.WunschStart[heim + 1] - d.WunschStart[heim]);
        int zweiter = AmSelbenTag(q, erster, runde);
        if (zweiter < 0 || !d.WunschInPlanung[erster] || d.WunschRunde[erster] != runde)
        {
            return false;
        }

        // Eine Zweitzeit gilt erst, wenn das andere Spiel schon steht.
        if (IstZweitzeit(erster))
        {
            (s, erster, q, zweiter) = (q, zweiter, s, erster);
        }

        return Hinlegen(s, erster) && Hinlegen(q, zweiter) && plan.Wunsch[s] == erster;
    }

    private bool IstZweitzeit(int wunsch) =>
        Terminoptionen.Hat(d.WunschOptionen[wunsch], Wunschterminoptionen.KoppelZweitzeit) || Terminoptionen.Hat(d.WunschOptionen[wunsch], Wunschterminoptionen.AuswaertsKoppelZweitzeit);

    private bool Hinlegen(int s, int wunsch) => plan.Wunsch[s] == wunsch || (zurueckAnzahl <= Hoechstens / 2 && Verlegen(s, wunsch, 1));

    /// <summary>Die Spiele bei zwei Gegnern, zu denen die Mannschaft zusammen fahren möchte.</summary>
    private (int Erstes, int Zweites) Auswaertspaar(int t)
    {
        (int a, int b, _) = d.Auswaertskoppeln[t][zufall.Next(d.Auswaertskoppeln[t].Length)];
        return a < 0 || b < 0 ? (-1, -1) : (Eines(d.Paarung[(a * d.N) + t]), Eines(d.Paarung[(b * d.N) + t]));
    }

    private int Eines(int[] spiele) => spiele.Length == 0 ? -1 : spiele[zufall.Next(spiele.Length)];

    /// <summary>Zwei Heimspiele der Mannschaft in derselben Runde.</summary>
    private (int Erstes, int Zweites) Heimpaar(int t)
    {
        int erstes = -1;
        int zweites = -1;
        int beginn = plan.SpieleAnzahl[t] == 0 ? 0 : zufall.Next(plan.SpieleAnzahl[t]);
        for (int i = 0; i < plan.SpieleAnzahl[t]; i++)
        {
            int s = plan.Spiele[t][(beginn + i) % plan.SpieleAnzahl[t]];
            if (plan.Heim[s] != t || plan.Datum[s] == 0.0)
            {
                continue;
            }

            if (erstes < 0)
            {
                erstes = s;
            }
            else if (plan.Runde[s] == plan.Runde[erstes] && (zweites < 0 || zufall.Next(3) == 0))
            {
                zweites = s;
            }
        }

        return (erstes, zweites);
    }

    /// <summary>Ein zufälliger Termin des Heimvereins am selben Tag zu einer anderen Zeit, auch ein belegter.</summary>
    private int AmSelbenTag(int s, int anderer, int runde)
    {
        int heim = plan.Heim[s];
        int gewaehlt = -1;
        int gesehen = 0;
        for (int w = d.WunschStart[heim]; w < d.WunschStart[heim + 1]; w++)
        {
            if (d.WunschTag[w] == d.WunschTag[anderer] && d.WunschDatum[w] != d.WunschDatum[anderer] && d.WunschInPlanung[w] && d.WunschRunde[w] == runde
                && zufall.Next(++gesehen) == 0)
            {
                gewaehlt = w;
            }
        }

        return gewaehlt;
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

        if (anzahl == weg.Length || plan.Fest[q])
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
            Kostenkriterium.Hallenbelegung or Kostenkriterium.ParalleleSpiele => mitVerein.AsSpan(0, mitVereinAnzahl),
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

        return plan.Verstoesse(t, gewichte.Kriterien[zeile - 1]);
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

        return Gerechtigkeit.Zuschlag(neueLasten);
    }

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

        ungleich = gewichte.Gerecht ? Gerechtigkeit.Zuschlag(lasten) : 0;
        Wert += ungleich;
        raenge[3] += ungleich;
    }
}
