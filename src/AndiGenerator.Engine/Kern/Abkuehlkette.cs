// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Kern;

/// <summary>
/// Ein Plan, der langsam „abkühlt“ (Simulated Annealing; Peter, 23.12.2026: „Hier müssen wir genau so suchen wie der Meinl“): Zufällige
/// Züge ändern ein bis wenige Spiele; bessere gelten immer, schlechtere um so seltener, je kälter es ist. Neu geschrieben am 31.12.2026:
/// Der <see cref="Schnellplan"/> bewertet mehrfach schneller, zwei Züge legen gewünschte Koppeln, und ein Speicher erspart Mannschaften,
/// deren Spiele schon einmal so lagen.
/// </summary>
internal sealed class Abkuehlkette
{
    /// <summary>
    /// So viel wiegt ein Spiel ohne Termin: mehr als zwei Verstöße gegen die Pflicht (<see cref="Abkuehlgewichte.Unterwegs"/>). Mit 1.000 ließ
    /// die Suche lieber ein Spiel weg, als einen unvermeidbaren Sperrtermin zu verletzen (31.12.2026).
    /// </summary>
    private const int Offen = 4000;

    /// <summary>
    /// So viel zählt ein fehlendes Spiel bei jeder der beiden Mannschaften in <see cref="BesterWert"/>: mehr als die Sperrtermine, die es
    /// verletzen kann. Sonst gälte ein Plan ohne das Spiel als besser (31.12.2026).
    /// </summary>
    private const int FehltJeMannschaft = 3;

    /// <summary>Mehr passt nicht in <see cref="BesterWert"/> (nur in Klassen, in denen kaum ein Spiel einen Termin hat).</summary>
    private const int OffenHoechstens = 900;

    /// <summary>So viel wiegt ein Spiel zur Zweitzeit einer Koppel ohne das andere.</summary>
    private const int NichtErlaubt = 400;

    /// <summary>So oft unter allen Zügen bekommt ein Spiel einen anderen Termin (gemessen an drei Klassen, wie die übrigen Anteile).</summary>
    private const int Umlegungen = 40;

    private const int Heimrechttausche = 20;

    private const int Gegnertausche = 30;

    private const int Auswaertskoppeln = 8;

    private const int Heimkoppeln = 4;

    /// <summary>So oft tauschen zwei Wochen (31.12.2026, gemessen an sechs Klassen; mehr hilft nicht und kostet Zeit).</summary>
    private const int Wochentausche = 10;

    /// <summary>So viele Spiele wechseln bei einem Wochentausch höchstens.</summary>
    private const int Wochenspiele = 24;

    /// <summary>So viel mehr als ein Verstoß gegen die Pflicht wiegt einer über einer Grenze (<see cref="Abkuehlgewichte.Grenzen"/>).</summary>
    private const int UeberGrenze = 3;

    /// <summary>So viele Mannschaftspläne merkt sich die Kette (Zweierpotenz).</summary>
    private const int Speicherbits = 15;

    private readonly Schnelldaten d;
    private readonly Abkuehlgewichte g;
    private readonly Schnellplan p;
    private readonly Random zufall;
    private readonly int[] zeilen;
    private readonly int[] gewicht;
    private readonly int[] rang;
    private readonly int[] rangfaktor;
    private readonly int[] last;
    private readonly Mannschaft[] stand;
    private readonly Mannschaft[] neu;
    private readonly int[] betroffene;
    private readonly bool[] dabei;
    private readonly int[] schluss;
    private readonly int verein;
    private readonly int vereinRangfaktor;
    private readonly bool schlussZaehlt;
    private readonly int bisWochentausche;
    private readonly int bisAuswaertskoppeln;
    private readonly int alleZuege;
    private readonly ulong[] speicherZahl = new ulong[1 << Speicherbits];
    private readonly Mannschaft[] speicher = new Mannschaft[1 << Speicherbits];
    private readonly (int Hoechstens, bool Pflicht)[] grenzen;
    private readonly ulong[] speicherGrenzen;
    private readonly ulong[] standGrenzen;
    private readonly ulong[] neuGrenzen;
    private readonly int[] grenzsummen;
    private readonly int[] neueGrenzsummen;
    private ulong begrenzt;
    private int ueberGewicht;
    private int ueber;
    private double strenge = 1;
    private long lastSumme;
    private double lastQuadrate;
    private int zuschlag;
    private int ohneSchluss;
    private bool schlussVeraltet;

    /// <summary>Initialisiert die Kette mit dem leeren Plan.</summary>
    /// <param name="d">Die Tabellen der Staffel.</param>
    /// <param name="startwert">Startwert der Zufallszahlen.</param>
    public Abkuehlkette(Schnelldaten d, int startwert)
    {
        ArgumentNullException.ThrowIfNull(d);
        this.d = d;
        g = d.Gewichte;
        p = new Schnellplan(d);
        zufall = new Random(startwert);
        zeilen = [.. g.Kriterien.Select(k => (int)k)];
        gewicht = [.. g.Gewichte.Select((_, i) => g.Unterwegs(i))];
        rang = g.Raenge;
        rangfaktor = [.. g.Kriterien.Select((_, i) => g.Raenge[i] == 3 ? g.Gewichte[i] : g.Vorgabengewichte[i])];
        last = g.Gerecht ? g.Lasten : new int[zeilen.Length];
        stand = new Mannschaft[d.N];
        neu = new Mannschaft[d.N];
        grenzen = [.. g.Grenzen];
        speicherGrenzen = new ulong[grenzen.Length == 0 ? 0 : 1 << Speicherbits];
        standGrenzen = new ulong[d.N];
        neuGrenzen = new ulong[d.N];
        grenzsummen = new int[grenzen.Length];
        neueGrenzsummen = new int[grenzen.Length];
        ueberGewicht = UeberGrenze * g.Unterwegs();
        betroffene = new int[d.N];
        dabei = new bool[d.N];
        schluss = new int[d.N * d.Runden];
        verein = d.D.GleicherVerein.Contains(true) ? g.GewichtVereinsintern : 0;
        vereinRangfaktor = g.RangVereinsintern == 3 ? g.GewichtVereinsintern : 1;
        schlussZaehlt = g.WieMeinl;
        bisWochentausche = Umlegungen + Heimrechttausche + Gegnertausche + Wochentausche;
        bisAuswaertskoppeln = bisWochentausche + (d.Auswaertspaare.Length == 0 ? 0 : Auswaertskoppeln);
        alleZuege = bisAuswaertskoppeln + (d.Heimpaare.Length == 0 ? 0 : Heimkoppeln);
        Bester = new int[d.Spiele];
        NeuZaehlen();
        BestenVergessen();
    }

    /// <summary>Holt den Wert des jetzigen Plans mit den Gewichten von unterwegs (kleiner ist besser).</summary>
    public int Wert { get; private set; }

    /// <summary>Holt den Rangwert des besten Plans: zuerst fehlende Spiele, dann Pflicht, Wünsche, Vorgaben und der Feinschliff.</summary>
    public long BesterWert { get; private set; }

    /// <summary>Holt den besten Plan: je Spiel seinen Termin.</summary>
    public int[] Bester { get; }

    /// <summary>Holt, wie viele Züge die Kette versucht hat.</summary>
    public long Zuege { get; private set; }

    /// <summary>Holt, wie viele Pläne die Kette bewertet hat.</summary>
    public long Bewertet { get; private set; }

    /// <summary>Der Teil eines Rangwerts vor dem Feinschliff: fehlende Spiele, Pflicht, Wünsche und Vorgaben.</summary>
    /// <param name="rangwert">Der Rangwert.</param>
    /// <returns>Der Teil; kleiner ist besser.</returns>
    public static long Vorrang(long rangwert) => rangwert / 1_000_000L;

    /// <summary>Eine Kette, die mit einem geladenen Plan beginnt.</summary>
    /// <param name="plan">Der Plan; ungültige Termine fallen weg.</param>
    /// <param name="gewichte">Die Gewichte.</param>
    /// <param name="startwert">Startwert der Zufallszahlen.</param>
    /// <returns>Die Kette; der geladene Plan gilt als ihr bester.</returns>
    public static Abkuehlkette AusPlan(RefPlan plan, Abkuehlgewichte gewichte, int startwert)
    {
        KernPlan kern = Schnelldaten.Bereinigt(new KernPlan(plan));
        var kette = new Abkuehlkette(new Schnelldaten(kern, gewichte), startwert);
        kette.Uebernehmen(kern.Wunsch);
        kette.BestenVergessen();
        return kette;
    }

    /// <summary>Wiegt Pflicht und Wünsche unterwegs mehr als sonst.</summary>
    /// <param name="faktor">So oft das übliche Gewicht.</param>
    public void Strenge(double faktor)
    {
        if (faktor == strenge)
        {
            return;
        }

        strenge = faktor;
        for (int i = 0; i < zeilen.Length; i++)
        {
            gewicht[i] = rang[i] is 0 or 4 || (rang[i] == 1 && !g.WieMeinl) ? (int)Math.Round(g.Unterwegs(i) * faktor) : g.Unterwegs(i);
        }

        ueberGewicht = (int)Math.Round(UeberGrenze * g.Unterwegs() * faktor);
        Array.Clear(speicherZahl);
        NeuZaehlen();
    }

    /// <summary>Macht mit einem Plan weiter; der eigene beste Plan bleibt.</summary>
    /// <param name="termine">Je Spiel sein Termin, −1 = keiner.</param>
    public void Uebernehmen(int[] termine)
    {
        foreach (int s in d.Beweglich)
        {
            if (p.Termin[s] >= 0)
            {
                p.Entfernen(s);
            }
        }

        foreach (int s in d.Beweglich)
        {
            if (termine[s] >= 0)
            {
                p.Setzen(s, termine[s]);
            }
        }

        p.Uebernehmen();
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
    /// <param name="zuege">So viele Züge.</param>
    public void Rechnen(double temperatur, int zuege)
    {
        Zuege += zuege;
        for (int i = 0; i < zuege; i++)
        {
            if (!Zug())
            {
                p.Zuruecknehmen();
                continue;
            }

            Bewertet++;
            if (Bewerten(Wert - (temperatur * Math.Log(1.0 - zufall.NextDouble()))))
            {
                p.Uebernehmen();
                BestenPruefen();
            }
            else
            {
                p.Zuruecknehmen();
            }
        }
    }

    private static void GrenzeDazu(int[] summen, ulong anzahlen, int faktor)
    {
        for (int i = 0; i < summen.Length; i++)
        {
            summen[i] += faktor * (int)((anzahlen >> (8 * i)) & byte.MaxValue);
        }
    }

    private static void Dazuzaehlen(ref Mannschaft m, int rang, int wert)
    {
        switch (rang)
        {
            case 0:
                m.Pflicht += wert;
                break;
            case 1:
                m.Wuensche += wert;
                break;
            case 2:
                m.Vorgaben += wert;
                break;
            case 3:
                m.Fein += wert;
                break;
            default:
                m.Vorab += wert;
                break;
        }
    }

    /// <summary>Ändert den Plan zufällig.</summary>
    /// <returns><c>false</c>, wenn der Zug nicht erlaubt ist.</returns>
    private bool Zug()
    {
        int s = d.Beweglich[zufall.Next(d.Beweglich.Length)];
        int art = zufall.Next(alleZuege);
        if (art < Umlegungen || p.Termin[s] < 0)
        {
            return Umlegen(s);
        }

        if (art < Umlegungen + Heimrechttausche)
        {
            return HeimrechtTauschen(s);
        }

        if (art < Umlegungen + Heimrechttausche + Gegnertausche)
        {
            return GegnerTauschen(s);
        }

        if (art < bisWochentausche)
        {
            return WochenTauschen(s);
        }

        return art < bisAuswaertskoppeln ? AuswaertsKoppeln() : HeimKoppeln();
    }

    /// <summary>Legt ein Spiel auf einen anderen Heimtermin derselben Runde.</summary>
    private bool Umlegen(int s)
    {
        int heim = d.Heim[s];
        int w = p.Termin[s];
        int runde = w >= 0 ? d.Runde[w] : zufall.Next(d.Runden);
        int[] termine = d.TermineJeRunde[(heim * d.Runden) + runde];
        if (termine.Length == 0)
        {
            return false;
        }

        int ziel = termine[zufall.Next(termine.Length)];
        return ziel != w && Verlegen(s, ziel, 2);
    }

    private bool Verlegen(int s, int ziel, int tiefe)
    {
        int alt = p.Termin[s];
        if (alt >= 0)
        {
            p.Entfernen(s);
        }

        if (p.Passt(s, ziel))
        {
            p.Setzen(s, ziel);
            return true;
        }

        Span<int> weg = stackalloc int[4];
        int anzahl = 0;
        if (!ImWeg(s, ziel, weg, ref anzahl))
        {
            return false;
        }

        Span<int> bisher = stackalloc int[4];
        for (int i = 0; i < anzahl; i++)
        {
            bisher[i] = p.Termin[weg[i]];
            p.Entfernen(weg[i]);
        }

        if (!p.Passt(s, ziel))
        {
            return false;
        }

        p.Setzen(s, ziel);
        for (int i = 0; i < anzahl; i++)
        {
            int q = weg[i];
            int runde = d.Runde[bisher[i]];
            if (alt >= 0 && d.Heim[q] == d.Heim[s] && d.Runde[alt] == runde && zufall.Next(2) == 0 && p.Passt(q, alt))
            {
                p.Setzen(q, alt);
                continue;
            }

            int neuer = Zufallstermin(q, runde, bisher[i]);
            if (neuer >= 0)
            {
                p.Setzen(q, neuer);
                continue;
            }

            int[] termine = d.TermineJeRunde[(d.Heim[q] * d.Runden) + runde];
            neuer = termine[zufall.Next(termine.Length)];
            if (tiefe == 0 || neuer == bisher[i] || !Verlegen(q, neuer, tiefe - 1))
            {
                return false;
            }
        }

        return true;
    }

    private bool ImWeg(int s, int ziel, Span<int> weg, ref int anzahl)
    {
        if (p.SpielAuf[ziel] >= 0 && !Dazu(p.SpielAuf[ziel], weg, ref anzahl))
        {
            return false;
        }

        for (int seite = 0; seite < 2; seite++)
        {
            int t = seite == 0 ? d.Heim[s] : d.Gast[s];
            if (!p.SpieltAm(t, ziel))
            {
                continue;
            }

            foreach (ref readonly Schnellplan.Eintrag x in p.Spiele(t))
            {
                if (d.Tag[x.Termin] == d.Tag[ziel] && !Dazu(x.Spiel, weg, ref anzahl))
                {
                    return false;
                }
            }
        }

        return anzahl > 0;
    }

    private bool Dazu(int q, Span<int> weg, ref int anzahl)
    {
        for (int i = 0; i < anzahl; i++)
        {
            if (weg[i] == q)
            {
                return true;
            }
        }

        if (anzahl == weg.Length || d.Fest[q] >= 0)
        {
            return false;
        }

        weg[anzahl++] = q;
        return true;
    }

    private int Zufallstermin(int s, int runde, int nicht)
    {
        int[] termine = d.TermineJeRunde[(d.Heim[s] * d.Runden) + runde];
        for (int i = 0; i < 12 && termine.Length > 0; i++)
        {
            int w = termine[zufall.Next(termine.Length)];
            if (w != nicht && p.Passt(s, w))
            {
                return w;
            }
        }

        return -1;
    }

    private int Nahe(int s, int runde, int tag)
    {
        if (zufall.Next(3) == 0)
        {
            return Zufallstermin(s, runde, -1);
        }

        int ziel = tag + zufall.Next(15) - 7;
        int bester = -1;
        int abstand = int.MaxValue;
        foreach (int w in d.TermineJeRunde[(d.Heim[s] * d.Runden) + runde])
        {
            int a = Math.Abs(d.Tag[w] - ziel);
            if (a < abstand && p.Passt(s, w))
            {
                abstand = a;
                bester = w;
            }
        }

        return bester;
    }

    private bool HeimrechtTauschen(int s)
    {
        int[] gegen = d.D.Paarung[(d.Gast[s] * d.N) + d.Heim[s]];
        if (gegen.Length == 0)
        {
            return false;
        }

        int q = gegen[zufall.Next(gegen.Length)];
        if (d.Fest[q] >= 0 || p.Termin[q] < 0)
        {
            return false;
        }

        int wS = p.Termin[s];
        int wQ = p.Termin[q];
        if (d.Runde[wS] == d.Runde[wQ])
        {
            return false;
        }

        p.Entfernen(s);
        p.Entfernen(q);
        int w = Nahe(s, d.Runde[wQ], d.Tag[wQ]);
        if (w < 0)
        {
            return false;
        }

        p.Setzen(s, w);
        w = Nahe(q, d.Runde[wS], d.Tag[wS]);
        if (w < 0)
        {
            return false;
        }

        p.Setzen(q, w);
        return true;
    }

    /// <summary>Zwei Gegner tauschen ihre Termine bei derselben Heimmannschaft: Deren eigener Plan bleibt.</summary>
    private bool GegnerTauschen(int s)
    {
        int heim = d.Heim[s];
        int w = p.Termin[s];
        ReadOnlySpan<Schnellplan.Eintrag> e = p.Spiele(heim);
        for (int versuch = 0; versuch < 4; versuch++)
        {
            Schnellplan.Eintrag x = e[zufall.Next(e.Length)];
            if (!x.Heim || x.Spiel == s || d.Fest[x.Spiel] >= 0 || d.Runde[x.Termin] != d.Runde[w])
            {
                continue;
            }

            int q = x.Spiel;
            int v = x.Termin;
            p.Entfernen(s);
            p.Entfernen(q);
            if (!p.Passt(s, v))
            {
                return false;
            }

            p.Setzen(s, v);
            if (!p.Passt(q, w))
            {
                return false;
            }

            p.Setzen(q, w);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Legt ein Spiel in eine andere Woche derselben Runde und tauscht dafür beide Wochen bei allen, die dadurch auch wechseln müssen: den
    /// Gegnern, die dort schon spielen, deren Gegnern und so weiter (31.12.2026). Einzelne Umlegungen kämen nur über viele schlechtere Pläne
    /// dorthin; deshalb blieb die Suche in Klassen ohne Koppeltermine nach einer halben Minute stehen.
    /// </summary>
    private bool WochenTauschen(int s)
    {
        int w = p.Termin[s];
        int[] termine = d.TermineJeRunde[(d.Heim[s] * d.Runden) + d.Runde[w]];
        int hier = d.Woche[w];
        int dort = d.Woche[termine[zufall.Next(termine.Length)]];
        if (hier == dort)
        {
            return false;
        }

        Span<int> spiele = stackalloc int[Wochenspiele];
        Span<int> ziele = stackalloc int[Wochenspiele];
        Span<int> runden = stackalloc int[Wochenspiele];
        spiele[0] = s;
        ziele[0] = dort;
        int anzahl = 1;
        for (int i = 0; i < anzahl; i++)
        {
            int q = spiele[i];
            if (!Mitwechseln(d.Heim[q], ziele[i], hier + dort, spiele, ziele, ref anzahl) || !Mitwechseln(d.Gast[q], ziele[i], hier + dort, spiele, ziele, ref anzahl))
            {
                return false;
            }
        }

        for (int i = 0; i < anzahl; i++)
        {
            runden[i] = d.Runde[p.Termin[spiele[i]]];
            p.Entfernen(spiele[i]);
        }

        for (int i = 0; i < anzahl; i++)
        {
            int[] moeglich = d.TermineJeWoche[(d.Heim[spiele[i]] * d.Wochen) + ziele[i] - d.ErsteWoche];
            int neuer = moeglich.Length == 0 ? -1 : moeglich[zufall.Next(moeglich.Length)];
            if (neuer < 0 || !p.Passt(spiele[i], neuer))
            {
                // Der Gastgeber hat in dieser Woche keinen Heimtermin: irgendein anderer.
                neuer = Zufallstermin(spiele[i], runden[i], -1);
            }

            if (neuer < 0)
            {
                return false;
            }

            p.Setzen(spiele[i], neuer);
        }

        return true;
    }

    /// <summary>Nimmt die Spiele einer Mannschaft in einer Woche zu denen, die in die andere wechseln.</summary>
    private bool Mitwechseln(int t, int woche, int beideWochen, Span<int> spiele, Span<int> ziele, ref int anzahl)
    {
        foreach (ref readonly Schnellplan.Eintrag x in p.Spiele(t))
        {
            if (d.Woche[x.Termin] != woche || spiele[..anzahl].Contains(x.Spiel))
            {
                continue;
            }

            if (anzahl == spiele.Length || d.Fest[x.Spiel] >= 0)
            {
                return false;
            }

            spiele[anzahl] = x.Spiel;
            ziele[anzahl++] = beideWochen - woche;
        }

        return true;
    }

    /// <summary>Legt beide Spiele einer gewünschten Auswärtskoppel auf ein mögliches Terminpaar; was im Weg ist, weicht aus.</summary>
    private bool AuswaertsKoppeln()
    {
        Schnelldaten.Koppelwunsch k = d.Auswaertspaare[zufall.Next(d.Auswaertspaare.Length)];
        int[] beiA = d.D.Paarung[(k.A * d.N) + k.Team];
        int[] beiB = d.D.Paarung[(k.B * d.N) + k.Team];
        if (beiA.Length != 1 || beiB.Length != 1 || d.Fest[beiA[0]] >= 0 || d.Fest[beiB[0]] >= 0)
        {
            return false;
        }

        int runde = zufall.Next(3) != 0 && p.Termin[beiA[0]] >= 0 ? d.Runde[p.Termin[beiA[0]]] : zufall.Next(d.Runden);
        (int Erster, int Zweiter)[] paare = k.Paare[runde];
        if (paare.Length == 0)
        {
            return false;
        }

        (int x, int y) = paare[zufall.Next(paare.Length)];
        return (p.Termin[beiA[0]] != x || p.Termin[beiB[0]] != y) && ZuZweit(beiA[0], x, beiB[0], y, runde);
    }

    /// <summary>Legt zwei Heimspiele auf ein Terminpaar, das als Heimkoppel gewünscht ist.</summary>
    private bool HeimKoppeln()
    {
        (int t, (int Erster, int Zweiter)[] paare) = d.Heimpaare[zufall.Next(d.Heimpaare.Length)];
        (int x, int y) = paare[zufall.Next(paare.Length)];
        int s = p.SpielAuf[x] >= 0 ? p.SpielAuf[x] : Heimspiel(t, d.Runde[x], -1);
        int q = p.SpielAuf[y] >= 0 ? p.SpielAuf[y] : Heimspiel(t, d.Runde[x], s);
        if (s < 0 || q < 0 || s == q || d.Fest[s] >= 0 || d.Fest[q] >= 0 || (p.Termin[s] == x && p.Termin[q] == y))
        {
            return false;
        }

        return ZuZweit(s, x, q, y, d.Runde[x]);
    }

    private int Heimspiel(int t, int runde, int nicht)
    {
        ReadOnlySpan<Schnellplan.Eintrag> e = p.Spiele(t);
        for (int i = 0; i < 8 && e.Length > 0; i++)
        {
            Schnellplan.Eintrag x = e[zufall.Next(e.Length)];
            if (x.Heim && x.Spiel != nicht && d.Runde[x.Termin] == runde)
            {
                return x.Spiel;
            }
        }

        return -1;
    }

    private bool ZuZweit(int s, int x, int q, int y, int runde)
    {
        if ((d.Merkmale[x] & (Schnelldaten.Zweitzeit | Schnelldaten.AuswaertsZweitzeit)) != 0)
        {
            (s, x, q, y) = (q, y, s, x);
        }

        return InRunde(s, runde) && Hinlegen(s, x) && InRunde(q, runde) && Hinlegen(q, y) && p.Termin[s] == x;
    }

    private bool Hinlegen(int s, int w) => p.Termin[s] == w || Verlegen(s, w, 2);

    /// <summary>Liegt das Spiel in der anderen Runde, tauscht es mit seinem Rückspiel das Heimrecht.</summary>
    private bool InRunde(int s, int runde)
    {
        int w = p.Termin[s];
        if (w < 0 || d.Runde[w] == runde)
        {
            return true;
        }

        int[] gegen = d.D.Paarung[(d.Gast[s] * d.N) + d.Heim[s]];
        if (gegen.Length != 1 || p.Termin[gegen[0]] < 0 || d.Fest[gegen[0]] >= 0)
        {
            return false;
        }

        p.Entfernen(s);
        p.Entfernen(gegen[0]);
        int neuer = Nahe(gegen[0], d.Runde[w], d.Tag[w]);
        if (neuer < 0)
        {
            return false;
        }

        p.Setzen(gegen[0], neuer);
        return true;
    }

    private bool Bewerten(double grenze)
    {
        int anzahl = 0;
        for (int i = 0; i < p.BetroffenAnzahl; i++)
        {
            betroffene[anzahl++] = p.Betroffen[i];
            dabei[p.Betroffen[i]] = true;
        }

        for (int i = 0; i < p.BetroffenAnzahl; i++)
        {
            foreach (int k in d.D.Vereinsteams[p.Betroffen[i]])
            {
                if (!dabei[k])
                {
                    dabei[k] = true;
                    betroffene[anzahl++] = k;
                }
            }
        }

        int wert = Wert - zuschlag - ueber;
        for (int i = 0; i < anzahl; i++)
        {
            int t = betroffene[i];
            dabei[t] = false;
            wert -= stand[t].Gewogen;
        }

        long summe = lastSumme;
        double quadrate = lastQuadrate;
        for (int i = 0; i < anzahl; i++)
        {
            if (wert > grenze)
            {
                return false;
            }

            int t = betroffene[i];
            neu[t] = Zaehlen(t);
            neuGrenzen[t] = begrenzt;
            wert += neu[t].Gewogen;
            summe += neu[t].Last - stand[t].Last;
            quadrate += ((double)neu[t].Last * neu[t].Last) - ((double)stand[t].Last * stand[t].Last);
        }

        int neuerZuschlag = Zuschlag(summe, quadrate);
        wert += neuerZuschlag;
        int neuUeber = 0;
        if (grenzen.Length > 0)
        {
            Array.Copy(grenzsummen, neueGrenzsummen, grenzsummen.Length);
            for (int i = 0; i < anzahl; i++)
            {
                GrenzeDazu(neueGrenzsummen, neuGrenzen[betroffene[i]], 1);
                GrenzeDazu(neueGrenzsummen, standGrenzen[betroffene[i]], -1);
            }

            (int pflicht, int uebrige) = Ueber(neueGrenzsummen);
            neuUeber = (pflicht + uebrige) * ueberGewicht;
            wert += neuUeber;
        }

        int neuOhne = ohneSchluss;
        if (schlussZaehlt)
        {
            for (int i = 0; i < p.BetroffenAnzahl; i++)
            {
                SchlussMerken(p.Betroffen[i]);
            }

            neuOhne = Schluss();
            wert += neuOhne - ohneSchluss;
        }

        if (wert > grenze)
        {
            if (schlussZaehlt)
            {
                schlussVeraltet = true;
            }

            return false;
        }

        for (int i = 0; i < anzahl; i++)
        {
            stand[betroffene[i]] = neu[betroffene[i]];
            standGrenzen[betroffene[i]] = neuGrenzen[betroffene[i]];
        }

        Array.Copy(neueGrenzsummen, grenzsummen, grenzsummen.Length);
        ueber = neuUeber;
        lastSumme = summe;
        lastQuadrate = quadrate;
        zuschlag = neuerZuschlag;
        ohneSchluss = neuOhne;
        Wert = wert;
        return true;
    }

    /// <summary>Wie viele Verstöße über den Grenzen liegen: bei der Pflicht und bei allem Übrigen.</summary>
    private (int Pflicht, int Uebrige) Ueber(int[] summen)
    {
        int pflicht = 0;
        int uebrige = 0;
        for (int i = 0; i < summen.Length; i++)
        {
            int mehr = Math.Max(0, summen[i] - grenzen[i].Hoechstens);
            pflicht += grenzen[i].Pflicht ? mehr : 0;
            uebrige += grenzen[i].Pflicht ? 0 : mehr;
        }

        return (pflicht, uebrige);
    }

    private void SchlussMerken(int t)
    {
        if (schlussVeraltet)
        {
            // Der letzte Zug galt nicht: seine Einträge neu lesen.
            schlussVeraltet = false;
            for (int q = 0; q < d.N; q++)
            {
                for (int r = 0; r < d.Runden; r++)
                {
                    schluss[(q * d.Runden) + r] = p.LetzteWoche(q, r);
                }
            }

            return;
        }

        for (int r = 0; r < d.Runden; r++)
        {
            schluss[(t * d.Runden) + r] = p.LetzteWoche(t, r);
        }
    }

    private int Schluss()
    {
        int anzahl = 0;
        for (int r = 0; r < d.Runden; r++)
        {
            int letzte = -1;
            for (int t = 0; t < d.N; t++)
            {
                letzte = Math.Max(letzte, schluss[(t * d.Runden) + r]);
            }

            int fehlen = 0;
            for (int t = 0; letzte >= 0 && t < d.N; t++)
            {
                fehlen += schluss[(t * d.Runden) + r] == letzte ? 0 : 1;
            }

            anzahl += Math.Max(0, fehlen - (d.N % 2));
        }

        return anzahl * Meinlwertung.Preis(Kostenkriterium.LetzterSpieltagLaenge);
    }

    private int Zuschlag(long summe, double quadrate)
    {
        if (!g.Gerecht)
        {
            return 0;
        }

        double mittel = (double)summe / d.N;
        return (int)Math.Round((g.WieMeinl ? 0.5 : 2) * Math.Sqrt(Math.Max(0, (quadrate / d.N) - (mittel * mittel))));
    }

    private Mannschaft Zaehlen(int t)
    {
        if (d.Verbunden)
        {
            return Rechnen(t);
        }

        ulong x = p.Pruefzahl(t) + (ulong)t;
        int platz = (int)(x >> (64 - Speicherbits));
        if (speicherZahl[platz] == x)
        {
            if (grenzen.Length > 0)
            {
                begrenzt = speicherGrenzen[platz];
            }

            return speicher[platz];
        }

        Mannschaft m = Rechnen(t);
        speicherZahl[platz] = x;
        speicher[platz] = m;
        if (grenzen.Length > 0)
        {
            speicherGrenzen[platz] = begrenzt;
        }

        return m;
    }

    private Mannschaft Rechnen(int t)
    {
        Span<int> z = stackalloc int[Schnellplan.Kriterien];
        var m = default(Mannschaft);
        int ohne = p.Zaehlen(t, z);
        m.Gewogen = ohne * NichtErlaubt;
        m.Vorab = ohne;
        begrenzt = 0;
        for (int i = 0; i < zeilen.Length; i++)
        {
            int anzahl = z[zeilen[i]];
            if (anzahl == 0)
            {
                continue;
            }

            if (i == g.ZeileWiederholt)
            {
                anzahl--;
            }

            if (grenzen.Length > 0 && g.Grenzgruppen[i] >= 0)
            {
                // Je Grenze ein Byte; so oft verfehlt keine Mannschaft ein Ziel.
                int stelle = 8 * g.Grenzgruppen[i];
                ulong bisher = (begrenzt >> stelle) & byte.MaxValue;
                begrenzt += (Math.Min(byte.MaxValue, bisher + (ulong)anzahl) - bisher) << stelle;
            }

            m.Gewogen += anzahl * gewicht[i];
            m.Last += anzahl * last[i];
            Dazuzaehlen(ref m, rang[i], anzahl * rangfaktor[i]);
        }

        if (verein != 0)
        {
            int anzahl = p.NichtAmAnfang(t);
            m.Gewogen += anzahl * verein;
            Dazuzaehlen(ref m, g.RangVereinsintern, anzahl * vereinRangfaktor);
        }

        // Fehlende Spiele zählen bei beiden Mannschaften.
        int fehlen = d.SpieleJe[t] - p.Spiele(t).Length;
        m.OhneTermin = fehlen;
        m.Gewogen += fehlen * Offen / 2;
        return m;
    }

    private void BestenPruefen()
    {
        long offen = 0;
        long pflicht = 0;
        long wuensche = 0;
        long vorgaben = 0;
        long fein = zuschlag + ohneSchluss;
        foreach (ref readonly Mannschaft m in stand.AsSpan())
        {
            offen += (m.OhneTermin * FehltJeMannschaft) + m.Vorab;
            pflicht += m.Pflicht;
            wuensche += m.Wuensche;
            vorgaben += m.Vorgaben;
            fein += m.Fein;
        }

        if (grenzen.Length > 0)
        {
            (int ueberPflicht, int uebrige) = Ueber(grenzsummen);
            offen += ueberPflicht;
            pflicht += uebrige;
        }

        long wert = (Math.Min(offen, OffenHoechstens) * 10_000_000_000_000_000L) + (pflicht * 10_000_000_000_000L) + (wuensche * 10_000_000_000L) + (vorgaben * 1_000_000L) + fein;
        if (wert < BesterWert)
        {
            BesterWert = wert;
            Array.Copy(p.Termin, Bester, Bester.Length);
        }
    }

    private void NeuZaehlen()
    {
        lastSumme = 0;
        lastQuadrate = 0;
        Wert = 0;
        Array.Clear(grenzsummen);
        for (int t = 0; t < d.N; t++)
        {
            stand[t] = Zaehlen(t);
            standGrenzen[t] = begrenzt;
            GrenzeDazu(grenzsummen, begrenzt, 1);
            Wert += stand[t].Gewogen;
            lastSumme += stand[t].Last;
            lastQuadrate += (double)stand[t].Last * stand[t].Last;
        }

        zuschlag = Zuschlag(lastSumme, lastQuadrate);
        schlussVeraltet = true;
        if (schlussZaehlt)
        {
            SchlussMerken(0);
            ohneSchluss = Schluss();
        }

        (int pflicht, int uebrige) = Ueber(grenzsummen);
        ueber = (pflicht + uebrige) * ueberGewicht;
        Wert += zuschlag + ohneSchluss + ueber;
    }

    /// <summary>Was die Verstöße einer Mannschaft wiegen, unterwegs und je Rang.</summary>
    private struct Mannschaft
    {
        public int Gewogen;
        public int Last;
        public int OhneTermin;
        public int Vorab;
        public int Pflicht;
        public int Wuensche;
        public int Vorgaben;
        public int Fein;
    }
}
