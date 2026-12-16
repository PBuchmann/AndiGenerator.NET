// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Application;

/// <summary>
/// Die Suche des normalen Modus nach Plänen zur Wahl (Peter, 16.12.2026: „verschiedene Optimierungsziele – der Klassenleiter
/// soll wählen, das Frontend einfach“): je <see cref="Schwerpunkt"/> eine <see cref="Variantensuche"/> mit ihrer Einteilung, alle
/// gleichzeitig (die Kerne geteilt, HiGHS nur für die Einteilung selbst). Alle zwei Sekunden zählt sie die besten Pläne nach der
/// Einteilung der Staffel (<see cref="Planmerkmale"/>) und wählt aus (<see cref="Planauswahl"/>). Ein Schwerpunkt endet, wenn ein
/// anderer Plan eine Weile alles erreicht, was er erreicht (die Kachel fällt weg), oder wenn er ausgereizt ist (nicht mehr besser
/// und HiGHS fertig) – frühestens nach <see cref="Schwerpunktzeiten.Mindestens"/>. Nach <see cref="Schwerpunktzeiten.Rueckfrage"/>
/// hält sie an, bis der Klassenleiter wählt oder weiterrechnen lässt.
/// </summary>
public sealed class Schwerpunktsuche : IDisposable
{
    private static readonly TimeSpan Takt = TimeSpan.FromSeconds(2);

    private readonly Staffel staffel;
    private readonly Berechnungsoptionen optionen;
    private readonly Schwerpunktzeiten zeiten;
    private readonly Stufeneinteilung massstab;
    private readonly int mannschaften;
    private readonly Lock sperre = new();
    private readonly List<Eintrag> eintraege = [];
    private readonly List<Thread> enden = [];
    private readonly Stopwatch uhr = new();
    private readonly Thread faden;
    private readonly ManualResetEventSlim aufwachen = new();
    private IReadOnlyList<Planwahl> auswahl = [];
    private TimeSpan rueckfrage;
    private bool angehalten;
    private bool fertig;
    private volatile bool beendet;

    private Schwerpunktsuche(Staffel staffel, Berechnungsoptionen optionen, Schwerpunktzeiten zeiten, IReadOnlyList<Schwerpunkt> schwerpunkte, Func<ISchrankenloeser>? loeser)
    {
        this.staffel = staffel;
        this.optionen = optionen;
        this.zeiten = zeiten;
        rueckfrage = zeiten.Rueckfrage;
        massstab = Stufeneinteilung.FuerStaffel(staffel);
        mannschaften = staffel.Mannschaften.Count;
        int kerne = Math.Max(1, Environment.ProcessorCount / Math.Max(1, schwerpunkte.Count));
        Variantenzeiten lang = Variantenzeiten.Standard with { Gesamt = TimeSpan.FromHours(4), Nachlauf = TimeSpan.Zero };
        foreach (Schwerpunkt s in schwerpunkte)
        {
            Stufeneinteilung e = Schwerpunkte.Einteilung(s, massstab);
            Variantensuche suche = Variantensuche.Starten(staffel with { Kriterienstufen = e.Text() }, optionen, lang, loeser, ausgleich: true, kerne, nurBasis: true);
            eintraege.Add(new Eintrag(s, e, suche));
        }

        uhr.Start();
        faden = new Thread(Beobachten) { IsBackground = true, Name = "Schwerpunktsuche" };
        faden.Start();
    }

    /// <summary>Startet die Suche.</summary>
    /// <param name="staffel">Die Staffel (ihre Einteilung ist der Maßstab und Ausgangspunkt aller Schwerpunkte).</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="zeiten">Die Zeiten, oder <c>null</c> für <see cref="Schwerpunktzeiten.Standard"/>.</param>
    /// <param name="nur">Nur diese Schwerpunkte, oder <c>null</c> für alle passenden (<see cref="Schwerpunkte.FuerStaffel"/>).</param>
    /// <param name="loeser">Der Löser für HiGHS, oder <c>null</c> für HiGHS selbst.</param>
    /// <returns>Die laufende Suche.</returns>
    public static Schwerpunktsuche Starten(Staffel staffel, Berechnungsoptionen optionen, Schwerpunktzeiten? zeiten = null, IReadOnlyList<Schwerpunkt>? nur = null, Func<ISchrankenloeser>? loeser = null)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        return new Schwerpunktsuche(staffel, optionen, zeiten ?? Schwerpunktzeiten.Standard, nur ?? Schwerpunkte.FuerStaffel(staffel), loeser);
    }

    /// <summary>Der Stand: je Schwerpunkt Plan, Kennzahlen und Verlauf, dazu die Auswahl.</summary>
    /// <returns>Der Stand.</returns>
    public Schwerpunktstand Stand()
    {
        lock (sperre)
        {
            TimeSpan jetzt = uhr.Elapsed;
            Schwerpunktlauf[] laeufe = [.. eintraege.Select(e => new Schwerpunktlauf(
                e.Schwerpunkt,
                e.Plan,
                e.Merkmale,
                angehalten && e.Zustand == Schwerpunktzustand.Rechnet ? Schwerpunktzustand.Angehalten : e.Zustand,
                jetzt - e.Verbessert,
                e.SchrankeA,
                e.SchrankeB,
                [.. e.Verlauf],
                e.WieBei))];
            return new Schwerpunktstand(jetzt, rueckfrage, angehalten, fertig, laeufe, auswahl);
        }
    }

    /// <summary>Rechnet nach der Rückfrage weiter (die angehaltenen Schwerpunkte).</summary>
    /// <param name="mehr">So viel länger bis zur nächsten Rückfrage.</param>
    public void Weiterrechnen(TimeSpan mehr)
    {
        lock (sperre)
        {
            rueckfrage = uhr.Elapsed + mehr;
            if (!angehalten)
            {
                return;
            }

            angehalten = false;
            foreach (Eintrag e in eintraege.Where(e => e.Zustand == Schwerpunktzustand.Rechnet))
            {
                e.Suche.Pausiert = false;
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
        lock (sperre)
        {
            foreach (Eintrag e in eintraege)
            {
                e.Suche.Beenden();
            }

            warten = [.. enden];
            fertig = true;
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
        foreach (Eintrag e in eintraege)
        {
            e.Suche.Dispose();
        }

        aufwachen.Dispose();
    }

    private void Beobachten()
    {
        while (!beendet)
        {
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
            }

            if (!halt && Schritt())
            {
                return;
            }
        }
    }

    /// <summary>Ein Takt: Pläne zählen, auswählen, Schwerpunkte beenden, nach der Rechenzeit anhalten.</summary>
    /// <returns><c>true</c>, wenn alle Schwerpunkte zu Ende sind.</returns>
    private bool Schritt()
    {
        // Zählen außerhalb der Sperre (eine Bewertung dauert).
        var neu = new List<(Eintrag E, Suchstand St, IReadOnlyList<Spiel>? Plan, Planmerkmale? M, Stufenwert? W)>();
        Eintrag[] rechnende;
        lock (sperre)
        {
            rechnende = [.. eintraege.Where(e => e.Zustand == Schwerpunktzustand.Rechnet)];
        }

        foreach (Eintrag e in rechnende)
        {
            Suchstand st = e.Suche.Stand();
            IReadOnlyList<Spiel>? plan = st.Laeufe.FirstOrDefault(l => l.Art == Laufart.Basis)?.Plan;
            if (plan is not { Count: > 0 } || ReferenceEquals(plan, e.Plan) || plan.Any(x => x.Zeitpunkt is null))
            {
                neu.Add((e, st, null, null, null));
                continue;
            }

            Planbewertung b = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, optionen);
            neu.Add((e, st, plan, Planmerkmale.Aus(b, massstab), e.Einteilung.Zaehlen(b)));
        }

        lock (sperre)
        {
            TimeSpan jetzt = uhr.Elapsed;
            foreach ((Eintrag e, Suchstand st, IReadOnlyList<Spiel>? plan, Planmerkmale? m, Stufenwert? w) in neu)
            {
                e.SchrankeA = st.SchrankeA ?? e.SchrankeA;
                e.SchrankeB = st.SchrankeB ?? e.SchrankeB;
                e.HighsFertig = st.Phase >= 1;
                if (plan is not null && m is not null && w is { } wert)
                {
                    bool besser = e.Wert is not { } alt || (wert.Harte, wert.A, wert.B, wert.CAnzahl).CompareTo((alt.Harte, alt.A, alt.B, alt.CAnzahl)) < 0;
                    e.Plan = plan;
                    e.Merkmale = m;
                    e.Wert = wert;
                    if (besser || e.Verlauf.Count == 0)
                    {
                        e.Verbessert = jetzt;
                        e.Verlauf.Add((jetzt, m));
                    }
                }

                if (st.Fertig)
                {
                    e.Zustand = Schwerpunktzustand.Beendet;
                }
            }

            auswahl = Planauswahl.Auswaehlen([.. eintraege.Where(e => e.Merkmale is not null && e.Zustand != Schwerpunktzustand.Ueberholt).Select(e => (e.Schwerpunkt, e.Merkmale!))], mannschaften);
            foreach (Eintrag e in eintraege.Where(e => e.Zustand == Schwerpunktzustand.Rechnet))
            {
                Planwahl? wahl = auswahl.FirstOrDefault(w => w.Schwerpunkt == e.Schwerpunkt);
                e.UeberholtSeit = wahl is { Bleibt: false } ? e.UeberholtSeit ?? jetzt : null;
                if (jetzt < zeiten.Mindestens)
                {
                    continue;
                }

                if (e.UeberholtSeit is TimeSpan seit && jetzt - seit >= zeiten.Ueberholt)
                {
                    e.Zustand = Schwerpunktzustand.Ueberholt;
                    e.WieBei = wahl?.WieBei;
                    Abschliessen(e);
                }
                else if (e.HighsFertig && jetzt - e.Verbessert >= zeiten.Ruhe)
                {
                    e.Zustand = Schwerpunktzustand.Ausgereizt;
                    Abschliessen(e);
                }
            }

            if (eintraege.All(e => e.Zustand != Schwerpunktzustand.Rechnet))
            {
                fertig = true;
                return true;
            }

            if (jetzt >= rueckfrage)
            {
                angehalten = true;
                uhr.Stop();
                foreach (Eintrag e in eintraege.Where(e => e.Zustand == Schwerpunktzustand.Rechnet))
                {
                    e.Suche.Pausiert = true;
                }
            }

            return false;
        }
    }

    /// <summary>Beendet die Suche eines Schwerpunkts im Hintergrund (das dauert ein paar Sekunden).</summary>
    private void Abschliessen(Eintrag e)
    {
        var t = new Thread(e.Suche.Beenden) { IsBackground = true, Name = "Schwerpunkt beenden" };
        enden.Add(t);
        t.Start();
    }

    /// <summary>Ein Schwerpunkt mit seiner Suche.</summary>
    private sealed class Eintrag(Schwerpunkt schwerpunkt, Stufeneinteilung einteilung, Variantensuche suche)
    {
        public Schwerpunkt Schwerpunkt { get; } = schwerpunkt;

        public Stufeneinteilung Einteilung { get; } = einteilung;

        public Variantensuche Suche { get; } = suche;

        public IReadOnlyList<Spiel> Plan { get; set; } = [];

        public Planmerkmale? Merkmale { get; set; }

        public Stufenwert? Wert { get; set; }

        public TimeSpan Verbessert { get; set; }

        public List<(TimeSpan Zeit, Planmerkmale Merkmale)> Verlauf { get; } = [];

        public Schwerpunktzustand Zustand { get; set; }

        public TimeSpan? UeberholtSeit { get; set; }

        public Schwerpunkt? WieBei { get; set; }

        public int? SchrankeA { get; set; }

        public int? SchrankeB { get; set; }

        public bool HighsFertig { get; set; }
    }
}
