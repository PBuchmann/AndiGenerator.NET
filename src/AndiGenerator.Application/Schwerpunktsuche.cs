// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Application;

/// <summary>
/// Die Suche des normalen Modus nach Plänen zur Wahl (Peter, 16.12.2026: „verschiedene Optimierungsziele – der Klassenleiter
/// soll wählen, das Frontend einfach“), in zwei Abschnitten:
/// <list type="number">
/// <item>Der <b>Grundplan</b>: die Einteilung der Staffel mit allen Kernen und HiGHS, bis HiGHS die Pflicht bewiesen hat
/// (höchstens <see cref="Schwerpunktzeiten.GrundHoechstens"/>). Er ist die Kachel „Wünsche der Vereine zuerst“ und rechnet danach
/// weiter, die übrigen warten so lange.</item>
/// <item>Die <b>Schwerpunkte</b>: je <see cref="Schwerpunkt"/> ein Lauf mit seiner Einteilung, alle vom Grundplan aus und
/// gleichzeitig (Kerne geteilt; Peter, 18.12.2026: „nach spätestens 5 Minuten drei bis vier Alternativen, die sich danach noch
/// verbessern“). Die Pflicht ist in jeder Einteilung dieselbe (<see cref="Schwerpunkte.Einteilung"/>), so hält
/// jeder Schwerpunkt sie wie der Grundplan.</item>
/// </list>
/// Alle zwei Sekunden zählt sie die besten Pläne nach der Einteilung der Staffel (<see cref="Planmerkmale"/>) und wählt aus
/// (<see cref="Planauswahl"/>). Ein Schwerpunkt endet, wenn ein anderer Plan eine Weile alles erreicht, was er erreicht (die
/// Kachel fällt weg), oder wenn er ausgereizt ist – frühestens <see cref="Schwerpunktzeiten.Mindestens"/> nach dem Grundplan.
/// Nach <see cref="Schwerpunktzeiten.Rueckfrage"/> hält sie an, bis der Klassenleiter wählt oder weiterrechnen lässt.
/// </summary>
public sealed class Schwerpunktsuche : IDisposable
{
    private static readonly TimeSpan Takt = TimeSpan.FromSeconds(2);

    /// <summary>Eine Lücke zwischen zwei Takten über so viel gilt als Pause des Rechners (Energiesparmodus), nicht als Rechenzeit.</summary>
    private static readonly TimeSpan Luecke = TimeSpan.FromSeconds(30);

    private readonly Staffel staffel;
    private readonly Berechnungsoptionen optionen;
    private readonly Schwerpunktzeiten zeiten;
    private readonly Func<ISchrankenloeser>? loeser;
    private readonly Stufeneinteilung massstab;
    private readonly int mannschaften;
    private readonly Lock sperre = new();
    private readonly List<Eintrag> eintraege = [];
    private readonly List<Thread> enden = [];
    private readonly List<Variantensuche> alle = [];
    private readonly Stopwatch uhr = new();
    private readonly Thread faden;
    private readonly ManualResetEventSlim aufwachen = new();
    private IReadOnlyList<Planwahl> auswahl = [];
    private TimeSpan rueckfrage;
    private TimeSpan? schwerpunkteAb;
    private IReadOnlyList<Spiel> grundplan = [];
    private int kerneJe = 1;
    private int gleichzeitig = 1;
    private TimeSpan pause;
    private TimeSpan letzterTakt;
    private bool angehalten;
    private bool fertig;
    private volatile bool beendet;

    private Schwerpunktsuche(Staffel staffel, Berechnungsoptionen optionen, Schwerpunktzeiten zeiten, IReadOnlyList<Schwerpunkt> schwerpunkte, Func<ISchrankenloeser>? loeser, bool wechselVorKoppeln)
    {
        this.staffel = MitSperrterminenZuerst(staffel);
        this.loeser = loeser;
        this.optionen = optionen;
        this.zeiten = zeiten;
        rueckfrage = zeiten.Rueckfrage;
        massstab = Stufeneinteilung.FuerStaffel(staffel);
        mannschaften = staffel.Mannschaften.Count;
        bool mitKoppeln = Schwerpunkte.MitKoppeln(staffel, optionen);
        foreach (Schwerpunkt s in schwerpunkte)
        {
            bool koppeln = Schwerpunkte.KoppelnZuerst(s, mitKoppeln, wechselVorKoppeln);
            eintraege.Add(new Eintrag(s, Schwerpunkte.Einteilung(s, massstab, koppeln)) { Vorgaben = Schwerpunkte.Vorgaben(s, massstab, koppeln) });
        }

        // Der Grundplan ist die Kachel „Wünsche der Vereine zuerst“ (oder die erste, wenn es sie nicht gibt).
        Variantenzeiten lang = Variantenzeiten.Standard with { Gesamt = TimeSpan.FromHours(4), Nachlauf = TimeSpan.Zero };
        Eintrag grund = eintraege.FirstOrDefault(e => e.Schwerpunkt == Schwerpunkt.Wuensche) ?? eintraege[0];
        grund.Suche = Variantensuche.Starten(this.staffel with { Kriterienstufen = grund.Einteilung.Text() }, optionen, lang, loeser, ausgleich: true, zeiten.Kerne, nurBasis: true, weiche: grund.Vorgaben);
        alle.Add(grund.Suche);
        grund.Zustand = Schwerpunktzustand.Rechnet;
        foreach (Eintrag e in eintraege.Where(e => e != grund))
        {
            e.Zustand = Schwerpunktzustand.Wartet;
        }

        uhr.Start();
        faden = new Thread(Beobachten) { IsBackground = true, Name = "Schwerpunktsuche" };
        faden.Start();
    }

    /// <summary>Startet die Suche.</summary>
    /// <param name="staffel">Die Staffel (ihre Einteilung ist der Maßstab und Ausgangspunkt aller Schwerpunkte).</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="zeiten">Die Zeiten, oder <c>null</c> für <see cref="Schwerpunktzeiten.Standard"/>.</param>
    /// <param name="nur">Nur diese Schwerpunkte, oder <c>null</c> für den des Programms (<see cref="Schwerpunkte.ImProgramm"/>).</param>
    /// <param name="loeser">Der Löser für HiGHS, oder <c>null</c> für HiGHS selbst.</param>
    /// <param name="wechselVorKoppeln">Ob „Heim und Auswärts im Wechsel“ den Wechsel vor die Koppeln stellt (<see cref="Verbandsprofil.WechselVorKoppeln"/>).</param>
    /// <returns>Die laufende Suche.</returns>
    public static Schwerpunktsuche Starten(Staffel staffel, Berechnungsoptionen optionen, Schwerpunktzeiten? zeiten = null, IReadOnlyList<Schwerpunkt>? nur = null, Func<ISchrankenloeser>? loeser = null, bool wechselVorKoppeln = false)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        IReadOnlyList<Schwerpunkt> liste = nur ?? Schwerpunkte.ImProgramm;
        if (liste.Count == 0)
        {
            throw new ArgumentException("Mindestens ein Schwerpunkt.", nameof(nur));
        }

        return new Schwerpunktsuche(staffel, optionen, zeiten ?? Schwerpunktzeiten.Standard, liste, loeser, wechselVorKoppeln);
    }

    /// <summary>Der Stand: je Schwerpunkt Plan und Kennzahlen, dazu die Auswahl.</summary>
    /// <returns>Der Stand.</returns>
    public Schwerpunktstand Stand()
    {
        lock (sperre)
        {
            TimeSpan jetzt = Rechenzeit();
            Schwerpunktlauf[] laeufe = [.. eintraege.Select(e => new Schwerpunktlauf(
                e.Schwerpunkt,
                e.Plan,
                e.Merkmale,
                angehalten && e.Zustand == Schwerpunktzustand.Rechnet ? Schwerpunktzustand.Angehalten : e.Zustand,
                jetzt - e.Verbessert,
                e.SchrankeA,
                e.SchrankeB,
                e.WieBei) { WuenscheVorn = e.Merkmale is { } m ? e.Einteilung.B.Sum(k => m.Anzahl.GetValueOrDefault(k)) : 0, Schlechteste = e.Schlechteste, LoeserRechnet = e.LoeserRechnet })];
            return new Schwerpunktstand(jetzt, rueckfrage, angehalten, fertig, laeufe, auswahl) { GrundplanFertig = schwerpunkteAb is not null };
        }
    }

    /// <summary>Rechnet nach der Rückfrage weiter (die angehaltenen Schwerpunkte).</summary>
    /// <param name="mehr">So viel länger bis zur nächsten Rückfrage.</param>
    public void Weiterrechnen(TimeSpan mehr)
    {
        lock (sperre)
        {
            rueckfrage = Rechenzeit() + mehr;
            if (!angehalten)
            {
                return;
            }

            angehalten = false;
            foreach (Eintrag e in eintraege.Where(e => e.Zustand == Schwerpunktzustand.Rechnet && e.Suche is not null))
            {
                e.Suche!.Pausiert = false;
            }

            uhr.Start();
        }

        aufwachen.Set();
    }

    /// <summary>Beendet die Suche (alle Schwerpunkte).</summary>
    public void Beenden()
    {
        beendet = true;
        aufwachen.Set();
        faden.Join(TimeSpan.FromSeconds(30));
        Thread[] warten;
        Variantensuche[] suchen;
        lock (sperre)
        {
            warten = [.. enden];
            suchen = [.. alle];
            fertig = true;
        }

        foreach (Variantensuche s in suchen)
        {
            s.Beenden();
        }

        foreach (Thread t in warten)
        {
            t.Join(TimeSpan.FromSeconds(30));
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Beenden();
        foreach (Variantensuche s in alle)
        {
            s.Dispose();
        }

        aufwachen.Dispose();
    }

    /// <summary>
    /// Stehen die Sperrtermine aller Mannschaften in der Pflicht (DTTB), gilt für sie „höchstens 0“ und sie kommen vor den übrigen
    /// Pflichten (Peter, 24.12.2026); eine eigene Grenze des Klassenleiters geht vor.
    /// </summary>
    private static Staffel MitSperrterminenZuerst(Staffel staffel)
    {
        Stufeneinteilung einteilung = Stufeneinteilung.FuerStaffel(staffel);
        if (einteilung.StufeVon(Kostenkriterium.SperrtermineViele) != Stufe.A || einteilung.StufeVon(Kostenkriterium.Sperrtermine) != Stufe.A)
        {
            return staffel;
        }

        var grenzen = new Dictionary<Kostenkriterium, int>(Kriteriengrenzen.Lesen(staffel.Kriteriengrenzen));
        grenzen.TryAdd(Kostenkriterium.Sperrtermine, 0);
        grenzen.TryAdd(Kostenkriterium.SperrtermineViele, 0);
        if (einteilung.WieMeinl)
        {
            // Sonst tauschte die Suche das vereinsinterne Spiel am Rundenanfang gegen „zusammen/im Wechsel mit“ (beide Pflicht).
            grenzen.TryAdd(Kostenkriterium.VereinsinterneSpieleAmAnfang, 0);
        }

        return staffel with { Kriteriengrenzen = Kriteriengrenzen.Text(grenzen) };
    }

    /// <summary>Was Verstöße nach dem ersten einer Mannschaft zusätzlich wiegen (<see cref="Stufeneinteilung.Wiederholungsgewicht"/>).</summary>
    private static int Wiederholt(Stufeneinteilung einteilung, Planbewertung b, Kostenkriterium k) =>
        einteilung.Wiederholungsgewicht(k) is > 0 and int gewicht ? gewicht * b.Mannschaften.Sum(m => Math.Max(0, m.JeKostenart[(int)k].Anzahl - 1)) : 0;

    /// <summary>In welcher Reihenfolge wartende Schwerpunkte starten (sie starten alle gleich nach dem Grundplan).</summary>
    private static int Reihenfolge(Schwerpunkt s) => s switch
    {
        Schwerpunkt.Wuensche => 0,
        Schwerpunkt.Ausgewogen => 1,
        Schwerpunkt.WenigeDoppelbelastungen => 2,
        Schwerpunkt.KeineLangenSerien => 3,
        _ => 4,
    };

    /// <summary>Die Rechenzeit: die Zeit seit dem Start ohne Pausen des Rechners (Peter, 17.12.2026: der Laptop schlief mitten im Test ein).</summary>
    private TimeSpan Rechenzeit() => uhr.Elapsed - pause;

    private void Beobachten()
    {
        while (!beendet)
        {
            // Nur das Warten zählt als Lücke: Dauerte ein Schritt bei hoher Last lange, sprang die Zeit sonst zurück und mit ihr die
            // Kurve (Peter, 23.12.2026).
            lock (sperre)
            {
                letzterTakt = uhr.Elapsed;
            }

            aufwachen.Wait(Takt);
            aufwachen.Reset();
            if (beendet)
            {
                return;
            }

            bool halt;
            lock (sperre)
            {
                halt = angehalten;

                // Schlief der Rechner, zählt die Lücke nicht – sonst wären nach dem Aufwachen alle Schwerpunkte „ausgereizt“.
                TimeSpan seit = uhr.Elapsed - letzterTakt;
                if (seit > Luecke)
                {
                    pause += seit - Takt;
                }
            }

            if (!halt && Schritt())
            {
                return;
            }
        }
    }

    /// <summary>Ein Takt: Pläne zählen, nach dem Grundplan die Schwerpunkte starten, auswählen, beenden, anhalten.</summary>
    /// <returns><c>true</c>, wenn alle Schwerpunkte zu Ende sind.</returns>
    private bool Schritt()
    {
        // Zählen außerhalb der Sperre (eine Bewertung dauert).
        var neu = new List<(Eintrag E, Suchstand St, IReadOnlyList<Spiel>? Plan, Planbewertung? B)>();
        Eintrag[] rechnende;
        lock (sperre)
        {
            rechnende = [.. eintraege.Where(e => e.Zustand == Schwerpunktzustand.Rechnet && e.Suche is not null)];
        }

        foreach (Eintrag e in rechnende)
        {
            Suchstand st = e.Suche!.Stand();
            IReadOnlyList<Spiel>? plan = st.Laeufe.FirstOrDefault(l => l.Art == Laufart.Basis)?.Plan;
            bool zaehlen = plan is { Count: > 0 } && !ReferenceEquals(plan, e.Plan) && plan.All(x => x.Zeitpunkt is not null);
            neu.Add((e, st, zaehlen ? plan : null, zaehlen ? Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan! }, optionen) : null));
        }

        lock (sperre)
        {
            TimeSpan jetzt = Rechenzeit();
            foreach ((Eintrag e, Suchstand st, IReadOnlyList<Spiel>? plan, Planbewertung? b) in neu)
            {
                Aktualisieren(e, st, plan, b, jetzt);
            }

            if (schwerpunkteAb is null)
            {
                GrundplanPruefen(jetzt);
            }

            Auswaehlen(jetzt);
            if (schwerpunkteAb is not null)
            {
                Nachruecken(jetzt);
            }

            if (eintraege.All(e => e.Zustand is not (Schwerpunktzustand.Rechnet or Schwerpunktzustand.Wartet)))
            {
                fertig = true;
                return true;
            }

            if (jetzt >= rueckfrage)
            {
                angehalten = true;
                uhr.Stop();
                foreach (Eintrag e in eintraege.Where(e => e.Zustand == Schwerpunktzustand.Rechnet && e.Suche is not null))
                {
                    e.Suche!.Pausiert = true;
                }
            }

            return false;
        }
    }

    private void Aktualisieren(Eintrag e, Suchstand st, IReadOnlyList<Spiel>? plan, Planbewertung? b, TimeSpan jetzt)
    {
        e.SchrankeA = st.SchrankeA ?? e.SchrankeA;

        // Nach der Wertung des Meinl-Generators gibt es keine Stufe B in der Suche, also auch keinen Beweis für die Wünsche.
        e.SchrankeB = e.Einteilung.WieMeinl ? null : st.SchrankeB ?? e.SchrankeB;
        e.HighsFertig = st.Phase >= 1;
        e.LoeserRechnet = st.LoeserRechnet;
        if (plan is not null && b is not null)
        {
            // Die Kriterien mit weicher Grenze 0 zählen nach B und vor dem übrigen C (wie im Automodus).
            double[] anzahl = Stufeneinteilung.Anzahlen(b).Anzahl;
            Stufenwert wert = e.Einteilung.Zaehlen(b) with { Weich = (int)Math.Round(e.Vorgaben.Keys.Sum(k => anzahl[(int)k] * e.Einteilung.Vorgabengewicht(k))) + e.Vorgaben.Keys.Sum(k => Wiederholt(e.Einteilung, b, k)) };
            if (e.Einteilung.Gerecht)
            {
                wert = wert with { CAnzahl = wert.CAnzahl + (Gerechtigkeit.Zuschlag(Gerechtigkeit.Lasten(b), e.Einteilung.WieMeinl) / (e.Einteilung.WieMeinl ? 1 : Stufeneinteilung.Verstossgewicht)) };
            }

            bool besser = e.Wert is not { } alt || (wert.Harte, wert.A, wert.B, wert.Weich, wert.CAnzahl).CompareTo((alt.Harte, alt.A, alt.B, alt.Weich, alt.CAnzahl)) < 0;
            e.StartWert ??= wert;
            e.Bewegt |= (wert.Harte, wert.A, wert.B, wert.Weich).CompareTo((e.StartWert.Value.Harte, e.StartWert.Value.A, e.StartWert.Value.B, e.StartWert.Value.Weich)) < 0;
            Planmerkmale m = Planmerkmale.Aus(b, massstab);
            e.Plan = plan;
            e.Merkmale = m;
            e.Schlechteste = Mannschaftslast.Text(b);
            e.Wert = wert;
            if (besser)
            {
                e.Verbessert = jetzt;
            }
        }

        if (st.Fertig && e.Zustand == Schwerpunktzustand.Rechnet)
        {
            e.Zustand = Schwerpunktzustand.Ausgereizt;
        }
    }

    /// <summary>Ist der Grundplan fertig, beginnen alle Schwerpunkte von ihm aus (die Pflicht als Grenze).</summary>
    private void GrundplanPruefen(TimeSpan jetzt)
    {
        Eintrag grund = eintraege.First(e => e.Suche is not null);

        // Die Schwerpunkte brauchen vom Grundplan vor allem die Pflicht (sie steht in jedem allein in A): Sobald HiGHS sie bewiesen
        // hat, geht es los, spätestens nach GrundHoechstens (Peter, 18.12.2026: „Ein normaler Klassenleiter wird nicht 10 Minuten
        // warten“ – in der Kreisklasse waren Pflicht und Wünsche nach anderthalb Minuten bewiesen, die übrigen warteten trotzdem).
        // Die Grenze steht seit 22.12.2026 schon da, bevor HiGHS mit den Wünschen fertig ist. Gestartet wird trotzdem erst danach: Auf
        // zwei Kernen nahmen die Schwerpunkte HiGHS sonst die Rechenzeit, die Wünsche blieben bei 22 statt 11 Verstößen stehen.
        // Danach senkt CP-SAT am Grundplan zuerst allein den Wechsel, davon gehen dann alle aus (Peter, 23.12.2026).
        if (grund.HighsFertig)
        {
            grund.FertigSeit ??= jetzt;
        }

        // Dasselbe gilt für die Abkühlsuche, die ohne den Löser weiter feilt.
        bool vorlaufVorbei = (!grund.LoeserRechnet && !Abkuehlsuche.Passt(optionen)) || (grund.FertigSeit is TimeSpan seit
            && (jetzt - seit >= zeiten.Vorlauf || (jetzt - seit >= zeiten.VorlaufRuhe && jetzt - grund.Verbessert >= zeiten.VorlaufRuhe)));
        bool pflichtBewiesen = vorlaufVorbei && grund.HighsFertig && grund.SchrankeA is int a && grund.Merkmale is { } m && m.Pflicht <= a;
        bool bereit = grund.Plan.Count > 0 && grund.Merkmale is not null
            && (pflichtBewiesen || jetzt >= zeiten.GrundHoechstens || (grund.HighsFertig && vorlaufVorbei && jetzt - grund.Verbessert >= zeiten.GrundRuhe) || grund.Zustand != Schwerpunktzustand.Rechnet);
        if (!bereit)
        {
            return;
        }

        schwerpunkteAb = jetzt;
        grundplan = grund.Plan;

        // Der Grundplan rechnet als „Wünsche zuerst“ weiter (mit seinen Kernen und dem, was HiGHS schon weiß). Die übrigen starten
        // alle gleich von ihm aus und teilen sich die Kerne – auf langsamen Rechnern mit je einem; eine Warteschlange ließ dort die
        // Alternativen erst nach vielen Minuten beginnen (Peter, 18.12.2026).
        int kerne = Math.Max(1, zeiten.Kerne ?? Environment.ProcessorCount);

        // Sind alle Wünsche erfüllt und gibt es keine kurzen Abstände, kann „Keine Spiele kurz hintereinander“ nichts mehr verbessern:
        // Er gilt gleich als erreicht und nimmt den übrigen keine Kerne weg (Peter, 23.12.2026).
        if (grund.Merkmale is { Pflicht: 0, Wuensche: 0, Doppelbelastungen: 0 }
            && eintraege.FirstOrDefault(e => e.Schwerpunkt == Schwerpunkt.WenigeDoppelbelastungen && e.Zustand == Schwerpunktzustand.Wartet) is { } unnoetig)
        {
            unnoetig.Plan = grund.Plan;
            unnoetig.Merkmale = grund.Merkmale;
            unnoetig.Schlechteste = grund.Schlechteste;
            unnoetig.Zustand = Schwerpunktzustand.Ueberholt;
        }

        int warten = eintraege.Count(e => e.Zustand == Schwerpunktzustand.Wartet);
        gleichzeitig = warten + eintraege.Count(e => e.Zustand == Schwerpunktzustand.Rechnet);
        kerneJe = Math.Max(1, kerne / Math.Max(1, warten + 1));
        if (warten > 0)
        {
            // Der Grundplan gibt seine Kerne an die übrigen ab (seine Wünsche und den Wechsel verbessert vor allem CP-SAT).
            grund.Suche?.KerneBegrenzen(kerneJe);
        }

        Nachruecken(jetzt);
    }

    /// <summary>Startet wartende Schwerpunkte, solange weniger als <see cref="gleichzeitig"/> rechnen (in der Reihenfolge des Vorrangs beim Warten).</summary>
    private void Nachruecken(TimeSpan jetzt)
    {
        IReadOnlyDictionary<Kostenkriterium, int> grenzen = Kriteriengrenzen.Lesen(staffel.Kriteriengrenzen);
        Variantenzeiten lang = Variantenzeiten.Standard with { Gesamt = TimeSpan.FromHours(4), Nachlauf = TimeSpan.Zero };
        while (eintraege.Count(e => e.Zustand == Schwerpunktzustand.Rechnet) < gleichzeitig
            && eintraege.Where(e => e.Zustand == Schwerpunktzustand.Wartet).OrderBy(e => Reihenfolge(e.Schwerpunkt)).FirstOrDefault() is { } e)
        {
            // Mit eigenem HiGHS für seine Einteilung, vom Grundplan aus (dritter Test: ohne HiGHS kamen die Schwerpunkte in der
            // Verbandsoberliga mit einem Teil der Kerne in vier Minuten nicht vom Grundplan weg).
            e.Suche = Variantensuche.Starten(staffel with { Kriterienstufen = e.Einteilung.Text(), Kriteriengrenzen = Kriteriengrenzen.Text(grenzen) }, optionen, lang, loeser, ausgleich: true, kerneJe, nurBasis: true, grundplan, e.Vorgaben);
            e.Suche.Pausiert = angehalten;
            alle.Add(e.Suche);
            e.Zustand = Schwerpunktzustand.Rechnet;
            e.Start = jetzt;
            e.Verbessert = jetzt;
            e.Wert = null;
            e.StartWert = null;
        }
    }

    /// <summary>Wählt aus und beendet überholte und ausgereizte Schwerpunkte (frühestens die Mindestzeit nach dem Grundplan).</summary>
    private void Auswaehlen(TimeSpan jetzt)
    {
        // Auch überholte Schwerpunkte zählen mit ihrem letzten Plan: Wird der Plan, der sie erreichte, danach in eine andere
        // Richtung besser, kommen sie wieder zur Wahl (Peter, 17.12.2026, vierter Test: in der Verbandsoberliga verschwand
        // „Wünsche zuerst“ über eine Kette – Wünsche ≈ Doppelbelastungen ≈ Wechsel – und am Ende blieb nur der Wechsel mit 30
        // Wünschen mehr). Sie rechnen nur nicht weiter.
        auswahl = Planauswahl.Auswaehlen([.. eintraege.Where(e => e.Merkmale is not null).Select(e => (e.Schwerpunkt, e.Merkmale!))], mannschaften);
        foreach (Eintrag e in eintraege.Where(e => e.Zustand == Schwerpunktzustand.Ueberholt))
        {
            e.WieBei = auswahl.FirstOrDefault(w => w.Schwerpunkt == e.Schwerpunkt)?.WieBei;
        }

        if (schwerpunkteAb is null)
        {
            return;
        }

        foreach (Eintrag e in eintraege.Where(e => e.Zustand == Schwerpunktzustand.Rechnet))
        {
            Planwahl? wahl = auswahl.FirstOrDefault(w => w.Schwerpunkt == e.Schwerpunkt);
            e.UeberholtSeit = wahl is { Bleibt: false } ? e.UeberholtSeit ?? jetzt : null;

            // Erst urteilen, wenn er sich vom Grundplan wegbewegt hat (in Stufe A oder B besser) – in großen Klassen dauert das mit
            // einem Teil der Kerne länger (zweiter Test: in der Verbandsoberliga fielen alle nach zwei Minuten unverändert weg).
            if (jetzt - e.Start < zeiten.Mindestens || (!e.Bewegt && jetzt - e.Start < zeiten.Spaetestens))
            {
                continue;
            }

            if (e.UeberholtSeit is TimeSpan seit && jetzt - seit >= zeiten.Ueberholt)
            {
                e.Zustand = Schwerpunktzustand.Ueberholt;
                e.WieBei = wahl?.WieBei;
                Abschliessen(e.Suche!);
            }
            else if (jetzt - e.Verbessert >= (e.LoeserRechnet ? 2 * zeiten.Ruhe : zeiten.Ruhe))
            {
                // Solange der Löser noch Schritte vor sich hat (Wechsel, dann Pausen), ist der Plan nicht ausgereizt; die doppelte
                // Ruhe begrenzt das (Peter, 23.12.2026).
                e.Zustand = Schwerpunktzustand.Ausgereizt;
                Abschliessen(e.Suche!);
            }
        }
    }

    /// <summary>Beendet eine Suche im Hintergrund (das dauert ein paar Sekunden).</summary>
    private void Abschliessen(Variantensuche suche)
    {
        var t = new Thread(suche.Beenden) { IsBackground = true, Name = "Schwerpunkt beenden" };
        enden.Add(t);
        t.Start();
    }

    /// <summary>Ein Schwerpunkt mit seiner Suche.</summary>
    private sealed class Eintrag(Schwerpunkt schwerpunkt, Stufeneinteilung einteilung)
    {
        public Schwerpunkt Schwerpunkt { get; } = schwerpunkt;

        public Stufeneinteilung Einteilung { get; } = einteilung;

        /// <summary>Holt die Kriterien mit weicher Grenze 0 (<see cref="Schwerpunkte.Vorgaben"/>).</summary>
        public IReadOnlyDictionary<Kostenkriterium, int> Vorgaben { get; init; } = new Dictionary<Kostenkriterium, int>();

        public Variantensuche? Suche { get; set; }

        public IReadOnlyList<Spiel> Plan { get; set; } = [];

        public Planmerkmale? Merkmale { get; set; }

        public string Schlechteste { get; set; } = string.Empty;

        public Stufenwert? Wert { get; set; }

        public TimeSpan Verbessert { get; set; }

        public Schwerpunktzustand Zustand { get; set; }

        public TimeSpan? UeberholtSeit { get; set; }

        public Schwerpunkt? WieBei { get; set; }

        public int? SchrankeA { get; set; }

        public int? SchrankeB { get; set; }

        public bool HighsFertig { get; set; }

        /// <summary>Holt oder setzt, seit wann Pflicht und Wünsche des Lösers feststehen, oder <c>null</c>.</summary>
        public TimeSpan? FertigSeit { get; set; }

        /// <summary>Holt oder setzt einen Wert, der angibt, ob der Löser (CP-SAT bzw. HiGHS) für diesen Schwerpunkt noch rechnet.</summary>
        public bool LoeserRechnet { get; set; }

        public Stufenwert? StartWert { get; set; }

        public bool Bewegt { get; set; }

        public TimeSpan Start { get; set; }
    }
}
