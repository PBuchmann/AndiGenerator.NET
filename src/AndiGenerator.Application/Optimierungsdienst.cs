// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Import;

namespace AndiGenerator.Application;

/// <summary>
/// Steuert die Generierung für die Oberfläche (MIGRATIONSPLAN E5 <c>IOptimizationService</c>, Original <c>TPlanOptimizer</c> und
/// Timer des Hauptfensters): Starten, Anhalten, Datenänderung übernehmen, Stand abfragen. Verbesserungen werden als Ereignis
/// gemeldet (aus einem Hintergrund-Thread, höchstens alle <see cref="Meldeabstand"/>).
/// </summary>
public sealed class Optimierungsdienst : IDisposable
{
    /// <summary>Abstand, in dem auf Verbesserungen geprüft wird.</summary>
    public static readonly TimeSpan Meldeabstand = TimeSpan.FromMilliseconds(500);

    /// <summary>Findet die Abkühlsuche so lange nichts Besseres, hilft der Löser auch beim Feinschliff.</summary>
    private static readonly TimeSpan Stehzeit = TimeSpan.FromSeconds(60);

    private readonly Lock sperre = new();
    private readonly Optimierungseinstellungen einstellungen;
    private readonly Stopwatch seitVerbesserung = new();
    private readonly Prozessormessung messung = new();
    private readonly Stopwatch kuehlzeit = new();
    private Inseloptimierer? optimierer;
    private CancellationTokenSource? beobachtung;
    private Thread? beobachter;
    private long fruehereDurchlaeufe;
    private int fruehereVerbesserungen;
    private double letzteKosten = -1;
    private int letzteVerbesserungen = -1;
    private bool pausiert;
    private bool automodus;
    private bool laufenderAutomodus;
    private volatile bool highsVorrang;
    private Teilneuplaner? teilneuplaner;
    private Abkuehlsuche? abkuehlsuche;
    private Stufeneinteilung? abkuehleinteilung;
    private long abkuehlplaene;
    private long abkuehlfund;
    private (Staffel Staffel, Berechnungsoptionen Optionen)? laufend;

    /// <summary>Legt den Dienst an.</summary>
    /// <param name="einstellungen">Einstellungen des Inselmodells; <c>null</c> = Standard.</param>
    public Optimierungsdienst(Optimierungseinstellungen? einstellungen = null)
    {
        this.einstellungen = einstellungen ?? Optimierungseinstellungen.Standard;
    }

    /// <summary>Ein besserer Plan wurde gefunden (Aufruf aus einem Hintergrund-Thread).</summary>
    public event EventHandler<Optimierungsstand>? Verbessert;

    /// <summary>Eine Generierung ist gestartet.</summary>
    public bool Laeuft
    {
        get
        {
            lock (sperre)
            {
                return optimierer is not null;
            }
        }
    }

    /// <summary>Angehalten; setzbar auch ohne laufende Generierung (gilt dann für den nächsten Start).</summary>
    public bool Pausiert
    {
        get
        {
            lock (sperre)
            {
                return pausiert;
            }
        }

        set
        {
            lock (sperre)
            {
                pausiert = value;
                if (optimierer is not null)
                {
                    optimierer.Pausiert = value;
                }

                abkuehlsuche?.Pausiert = value;
                if (value)
                {
                    kuehlzeit.Stop();
                }
                else if (abkuehlsuche is not null)
                {
                    kuehlzeit.Start();
                }
            }
        }
    }

    /// <summary>
    /// Mit Automodus (MIGRATIONSPLAN Abschnitt 11): Die Suche lenkt sich selbst über die Gewichte, um Verstöße der
    /// Stufen A und B herauszudrängen und danach C zu glätten. Gilt ab dem nächsten <see cref="Starten"/>.
    /// </summary>
    public bool Automodus
    {
        get
        {
            lock (sperre)
            {
                return automodus;
            }
        }

        set
        {
            lock (sperre)
            {
                automodus = value;
            }
        }
    }

    /// <summary>
    /// Vorrang für HiGHS: Solange die untere Schranke die Stufe A rechnet, wartet die Teilneuplanung – HiGHS bekommt die Kerne.
    /// Danach rechnet sie gleich mit: Sie senkt B meist schneller als die weiteren Schritte der Kette.
    /// </summary>
    public bool HighsVorrang
    {
        get => highsVorrang;
        set => highsVorrang = value;
    }

    /// <summary>Fehler, an dem die Generierung abgebrochen ist; <c>null</c>, solange alles läuft.</summary>
    public Exception? Fehler
    {
        get
        {
            lock (sperre)
            {
                return optimierer?.Fehler;
            }
        }
    }

    private static int Inselkerne => Math.Max(1, Environment.ProcessorCount / 8);

    /// <summary>
    /// Ob die laufende Generierung wie der normale Modus rechnet: Einteilung in vier Stufen oder Wertung wie Meinl. Dann rechnet der Löser
    /// mit <see cref="Stufenschranke.Mitrechnen"/> bis zum Ende mit.
    /// </summary>
    /// <param name="einteilung">Die Einteilung.</param>
    /// <returns><c>true</c> bei vier Stufen oder der Wertung wie Meinl.</returns>
    public static bool WieNormalmodus(Stufeneinteilung einteilung)
    {
        ArgumentNullException.ThrowIfNull(einteilung);
        return einteilung.VierStufen || einteilung.WieMeinl;
    }

    /// <summary>
    /// Startet die Generierung. Das Original beginnt nach dem Öffnen mit leerem Plan; mit <paramref name="ausgangsplan"/>
    /// wird von einem vorhandenen Plan aus weitergerechnet (ungültige Termine werden entfernt).
    /// </summary>
    /// <param name="staffel">Staffel.</param>
    /// <param name="optionen">Berechnungsoptionen.</param>
    /// <param name="ausgangsplan">Ausgangsplan oder <c>null</c> für einen leeren Plan.</param>
    public void Starten(Staffel staffel, Berechnungsoptionen optionen, IReadOnlyList<Spiel>? ausgangsplan = null)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        Stoppen();
        lock (sperre)
        {
            fruehereDurchlaeufe = 0;
            abkuehlplaene = 0;
            fruehereVerbesserungen = 0;

            // Bei „nur Rückrunde“ bleibt die Vorrunde aus click-TT fest, auch mit leerem oder gemerktem Startplan.
            NeuStarten(staffel with { BestehenderSpielplan = Vorrunde.Festhalten(staffel, optionen, ausgangsplan) }, optionen, ausgangsplan is { Count: > 0 });
        }

        beobachtung = new CancellationTokenSource();
        CancellationToken token = beobachtung.Token;
        beobachter = new Thread(() => Beobachten(token)) { IsBackground = true, Name = "Generierung beobachten" };
        beobachter.Start();
    }

    /// <summary>
    /// Übernimmt geänderte Stammdaten oder Optionen während der Generierung (Original <c>setNewPlanData</c>):
    /// Der beste Plan bleibt Ausgangspunkt, soweit seine Termine gültig bleiben.
    /// </summary>
    /// <param name="staffel">Neue Staffel.</param>
    /// <param name="optionen">Neue Optionen.</param>
    public void DatenAendern(Staffel staffel, Berechnungsoptionen optionen)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        lock (sperre)
        {
            if (optimierer is null)
            {
                return;
            }

            Optimierungsergebnis bisher = optimierer.BesterStand();
            fruehereDurchlaeufe += optimierer.Durchlaeufe;
            fruehereVerbesserungen += bisher.Verbesserungen;
            AbkuehlenBeenden();

            // Die alte Suche endet im Hintergrund: Die Teilneuplanung wartet bis zu 3 s auf den Löser, und die Oberfläche hinge so lange.
            (Teilneuplaner? alterPlaner, Inseloptimierer alterOptimierer) = (teilneuplaner, optimierer);
            teilneuplaner = null;
            alterOptimierer.Pausiert = true;
            _ = Task.Run(
                () =>
                {
                    alterPlaner?.Dispose();
                    alterOptimierer.Dispose();
                },
                CancellationToken.None);

            // Wechsel von der Kostenoptimierung in den Automodus: Der Plan ist schon optimiert, keine neue Basisoptimierung.
            bool wechselZumAutomodus = automodus && !laufenderAutomodus && bisher.Spiele.Count > 0;
            NeuStarten(staffel with { BestehenderSpielplan = Vorrunde.Festhalten(staffel, optionen, bisher.Spiele) }, optionen, ausgangsplanMelden: true, ohneGrundlauf: wechselZumAutomodus);
        }
    }

    /// <summary>
    /// Automodus: übernimmt Schranke und Plan aus HiGHS in die laufende Generierung (siehe
    /// <see cref="Inseloptimierer.HighsEinspielen"/>).
    /// </summary>
    /// <param name="plan">Plan aus HiGHS (leer = keiner).</param>
    /// <param name="schrankeA">Bewiesene Schranke der Summe der Stufe A, oder <c>null</c>.</param>
    /// <param name="schrankeB">Bewiesene Schranke der Summe der Stufe B (bei bestmöglichem A), oder <c>null</c>.</param>
    public void HighsEinspielen(IReadOnlyList<Spiel> plan, int? schrankeA, int? schrankeB)
    {
        lock (sperre)
        {
            optimierer?.HighsEinspielen(plan, schrankeA, schrankeB);
        }
    }

    /// <summary>
    /// Automodus: bietet einen Zwischenplan aus HiGHS sofort an (siehe <see cref="Inseloptimierer.PlanEinspielen"/>) – ist er
    /// nach Stufen besser, wird er bester Plan, und alle Inseln, die in A oder B schlechter sind, beginnen mit ihm. Während der
    /// Basisoptimierung wird nichts übernommen.
    /// </summary>
    /// <param name="plan">Der Plan.</param>
    /// <param name="herkunft">Für das Protokoll des Automodus.</param>
    /// <param name="inselnNachziehen">
    /// Alle Inseln, die in A oder B schlechter sind, beginnen mit ihm (am Ende eines Schritts); <c>false</c> für Pläne mitten
    /// in einem Schritt – dann nur die schlechteste, sonst begännen alle Inseln alle paar Sekunden neu.
    /// </param>
    public void PlanAnbieten(IReadOnlyList<Spiel> plan, string herkunft, bool inselnNachziehen = true)
    {
        Inseloptimierer? o;
        lock (sperre)
        {
            o = laufenderAutomodus ? optimierer : null;
        }

        o?.PlanEinspielen(plan, herkunft, inselnNachziehen);
    }

    /// <summary>
    /// Übernimmt geänderte Grenzen des Staffelleiters je Kriterium in den laufenden Automodus (ohne Neustart): Jeder Verstoß
    /// darüber zählt wie ein harter Fehler. Bei der Kostenoptimierung ändert sich nichts.
    /// </summary>
    /// <param name="grenzen">Je Kriterium die Grenze (leer: keine).</param>
    public void GrenzenSetzen(IReadOnlyDictionary<Kostenkriterium, int> grenzen)
    {
        ArgumentNullException.ThrowIfNull(grenzen);
        lock (sperre)
        {
            if (laufenderAutomodus)
            {
                optimierer?.GrenzenSetzen(abkuehleinteilung is { } e ? Loesergruppen.MitSperrterminenZuerst(e, grenzen) : grenzen);
                if (laufend is { } l)
                {
                    laufend = (l.Staffel with { Kriteriengrenzen = Kriteriengrenzen.Text(grenzen) }, l.Optionen);
                    AbkuehlenStarten();
                }
            }
        }
    }

    /// <summary>
    /// Übernimmt eine geänderte Einteilung der Kriterien in den laufenden Automodus: keine neue Basisoptimierung, er macht
    /// beim wichtigsten geänderten Kriterium weiter. Bei der Kostenoptimierung ändert sich nichts.
    /// </summary>
    /// <param name="neu">Die neue Einteilung.</param>
    public void EinteilungAendern(Stufeneinteilung neu)
    {
        ArgumentNullException.ThrowIfNull(neu);
        lock (sperre)
        {
            if (optimierer is not null && laufend is { } l && (WieNormalmodus(neu) || abkuehleinteilung is not null))
            {
                // Punkte und Wertung stecken im Aufbau der Suche: Sie beginnt neu, vom besten Plan aus.
                DatenAendern(l.Staffel with { Kriterienstufen = neu.Text() }, l.Optionen);
                return;
            }

            optimierer?.EinteilungAendern(neu);
            TeilneuplanungStarten(neu);
        }
    }

    /// <summary>Holt den besten Plan des Automodus (nach der Basisoptimierung), z. B. als Startlösung für HiGHS.</summary>
    /// <returns>Der Plan, oder <c>null</c>, wenn es (noch) keinen gibt.</returns>
    public IReadOnlyList<Spiel>? BesterPlan()
    {
        lock (sperre)
        {
            return laufenderAutomodus ? optimierer?.BesterGelenkt()?.Plan : null;
        }
    }

    /// <summary>Hält die Generierung an und stellt beim <see cref="IDisposable.Dispose"/> den vorherigen Zustand wieder her.</summary>
    /// <returns>Der Bereich; typischerweise mit <c>using</c> um einen Dialog.</returns>
    public IDisposable Anhalten()
    {
        bool vorher = Pausiert;
        Pausiert = true;
        return new Pausenbereich(this, vorher);
    }

    /// <summary>Aktueller Stand der Generierung.</summary>
    /// <returns>Der Stand; <see cref="Optimierungsstand.Leer"/>, wenn keine Generierung läuft.</returns>
    public Optimierungsstand Stand()
    {
        lock (sperre)
        {
            return StandIntern();
        }
    }

    /// <summary>Ob die Abkühlsuche seit einer Minute nichts Besseres findet; dann hilft der Löser auch beim Feinschliff.</summary>
    /// <returns><c>true</c>, wenn sie steht oder nicht rechnet.</returns>
    public bool AbkuehlenSteht()
    {
        lock (sperre)
        {
            return abkuehlsuche is null || kuehlzeit.Elapsed - TimeSpan.FromTicks(Interlocked.Read(ref abkuehlfund)) >= Stehzeit;
        }
    }

    /// <summary>Beendet die Generierung (Original <c>KillOptimizer</c>).</summary>
    public void Stoppen()
    {
        beobachtung?.Cancel();
        beobachter?.Join();
        beobachtung?.Dispose();
        beobachtung = null;
        beobachter = null;
        lock (sperre)
        {
            AbkuehlenBeenden();
            TeilneuplanungBeenden();
            optimierer?.Dispose();
            optimierer = null;
        }
    }

    /// <inheritdoc/>
    public void Dispose() => Stoppen();

    /// <summary>Stand ohne eigene Sperre (Aufrufer hält <c>sperre</c>).</summary>
    private Optimierungsstand StandIntern()
    {
        if (optimierer is null)
        {
            return Optimierungsstand.Leer;
        }

        long gekuehlt = abkuehlplaene + (abkuehlsuche?.Plaene ?? 0);
        double gekuehltProSekunde = abkuehlsuche is not null && kuehlzeit.Elapsed.TotalSeconds > 1 ? abkuehlsuche.Plaene / kuehlzeit.Elapsed.TotalSeconds : 0;
        (Optimierungsergebnis bester, Lenkungsstand? lenkung, Maschinenraum raum) = optimierer.Momentaufnahme();
        TimeSpan? fund = abkuehlfund > 0 ? kuehlzeit.Elapsed - TimeSpan.FromTicks(Interlocked.Read(ref abkuehlfund)) : null;
        return new Optimierungsstand(
            true,
            pausiert,
            fruehereDurchlaeufe + optimierer.Durchlaeufe + gekuehlt,
            optimierer.PlaeneProSekunde + gekuehltProSekunde,
            bester.Kosten,
            fruehereVerbesserungen + bester.Verbesserungen,
            seitVerbesserung.Elapsed,
            optimierer.SpezialKostenart,
            bester.Spiele,
            lenkung,
            raum,
            teilneuplaner?.Stand,
            messung.Messen())
        {
            Abkuehlen = abkuehlsuche is null ? null : new Abkuehlstand(gekuehlt, fund, Environment.ProcessorCount),
        };
    }

    private void NeuStarten(Staffel staffel, Berechnungsoptionen optionen, bool ausgangsplanMelden, bool ohneGrundlauf = false)
    {
        // Der Automodus lenkt nach der Einteilung der Kriterien, die der Staffelleiter in der Qualitätsansicht gewählt hat.
        // Vier Stufen und die Wertung wie Meinl rechnet er wie der normale Modus: mit Abkühlsuche und ohne Basisoptimierung.
        Stufeneinteilung einteilung = Stufeneinteilung.FuerStaffel(staffel);
        abkuehleinteilung = automodus && WieNormalmodus(einteilung) ? Schwerpunkte.Einteilung(Schwerpunkt.Wuensche, einteilung) : null;
        Optimierungseinstellungen e = einstellungen with
        {
            Automodus = automodus,
            AutoStufen = abkuehleinteilung ?? einteilung,
            AutoOhneGrundlauf = ohneGrundlauf || abkuehleinteilung is not null,
            Fadenstart = Rechenfaeden.SucheBeginnt,
        };
        Rechenfaeden.SucheVergessen();
        messung.Zuruecksetzen();

        staffel = abkuehleinteilung is { } a ? staffel with { Kriterienstufen = a.Text() } : staffel;
        optimierer = new Inseloptimierer(staffel, optionen, e);
        laufenderAutomodus = automodus;
        optimierer.Pausiert = pausiert;
        if (automodus)
        {
            IReadOnlyDictionary<Kostenkriterium, int> grenzen = Kriteriengrenzen.Lesen(staffel.Kriteriengrenzen);
            optimierer.GrenzenSetzen(abkuehleinteilung is null ? grenzen : Loesergruppen.MitSperrterminenZuerst(abkuehleinteilung, grenzen));
            if (abkuehleinteilung is not null && Schwerpunkte.Vorgaben(Schwerpunkt.Wuensche, abkuehleinteilung) is { Count: > 0 } vorgaben)
            {
                optimierer.WeicheGrenzenSetzen(vorgaben, vorgaben.Keys);
            }
        }

        optimierer.Starten();
        laufend = (staffel, optionen);
        AbkuehlenStarten();
        TeilneuplanungStarten(e.AutoStufen ?? Stufeneinteilung.Standard);

        // Ein vorgegebener Ausgangsplan (Start mit gemerktem Plan, neu bewerteter Plan nach einer Datenänderung) wird
        // sofort gemeldet: Er ist der beste Plan, und ohne Meldung blieben Ansichten und Pflichtregeln leer, bis er
        // übertroffen wird. Ohne Ausgangsplan (noch keine Termine) wird erst der erste gefundene Plan gemeldet.
        letzteKosten = ausgangsplanMelden ? -1 : optimierer.BesterStand().Kosten;
        letzteVerbesserungen = ausgangsplanMelden ? -1 : optimierer.BesterStand().Verbesserungen;
        seitVerbesserung.Restart();
    }

    /// <summary>
    /// Automodus mit HiGHS: Teilneuplanung nebenher (MIGRATIONSPLAN O7 Schritt 3) – nach der Basisoptimierung plant sie
    /// Ausschnitte des besten Plans neu und spielt bessere Pläne ein. Eine laufende endet vorher.
    /// </summary>
    private void TeilneuplanungStarten(Stufeneinteilung einteilung)
    {
        // Der Optimierer läuft weiter: Die alte Teilneuplanung endet im Hintergrund (sie bricht ab, wartet aber bis zu 3 s auf
        // HiGHS) – sonst hinge die Oberfläche, z. B. beim Umstufen eines Kriteriums.
        if (teilneuplaner is { } alt)
        {
            teilneuplaner = null;
            _ = Task.Run(alt.Dispose, CancellationToken.None);
        }

        if (optimierer is null || !laufenderAutomodus || laufend is not { } l || !Stufenschranke.Verfuegbar)
        {
            return;
        }

        int? arbeiter = abkuehlsuche is null ? null : Inselkerne;
        teilneuplaner = new Teilneuplaner(optimierer, l.Staffel, l.Optionen, new Highsbruecke(), einteilung.Vervollstaendigt(), null, () => highsVorrang, arbeiter: arbeiter, linienloeser: Stufenschranke.Linienloeser, linien: Stufenschranke.Linien);
        teilneuplaner.Starten();
    }

    /// <summary>Startet die Abkühlsuche mit der jetzigen Einteilung; ihre Pläne gelten wie die des Lösers (Aufruf mit Sperre).</summary>
    private void AbkuehlenStarten()
    {
        AbkuehlenBeenden();
        if (optimierer is not { } ziel || abkuehleinteilung is not { } einteilung || laufend is not { } l || !Abkuehlsuche.Passt(l.Optionen))
        {
            return;
        }

        // Neben ihr rechnen die Inseln nur mit wenigen Kernen (Peter, 24.12.2026: Sie findet viel bessere Pläne).
        ziel.Kerngrenze = Inselkerne;
        Interlocked.Exchange(ref abkuehlfund, 0);
        kuehlzeit.Restart();
        abkuehlsuche = new Abkuehlsuche(
            l.Staffel,
            l.Optionen,
            einteilung,
            Schwerpunkte.Vorgaben(Schwerpunkt.Wuensche, einteilung).Keys,
            Environment.ProcessorCount,
            plan =>
            {
                Interlocked.Exchange(ref abkuehlfund, Math.Max(1, kuehlzeit.Elapsed.Ticks));
                ziel.PlanEinspielen(plan, Inseloptimierer.Abkuehlen);
            },
            Loesergruppen.Zuerst(Loesergruppen.MitSperrterminenZuerst(einteilung, Kriteriengrenzen.Lesen(l.Staffel.Kriteriengrenzen))),
            Rechenfaeden.SucheBeginnt)
        {
            Pausiert = pausiert,
        };
        if (pausiert)
        {
            kuehlzeit.Stop();
        }
    }

    private void AbkuehlenBeenden()
    {
        abkuehlplaene += abkuehlsuche?.Plaene ?? 0;
        abkuehlsuche?.Dispose();
        abkuehlsuche = null;
    }

    private void TeilneuplanungBeenden()
    {
        teilneuplaner?.Dispose();
        teilneuplaner = null;
    }

    private void Beobachten(CancellationToken token)
    {
        while (!token.WaitHandle.WaitOne(Meldeabstand))
        {
            Optimierungsstand? neu = null;
            lock (sperre)
            {
                if (optimierer is null)
                {
                    continue;
                }

                // Vorrang für HiGHS (Automodus): So viele Rechen-Threads der Inseln ruhen, wie HiGHS gerade Rechnungen laufen hat
                // (je Rechnung ein Kern; mindestens ein Thread sucht weiter).
                optimierer.Ruhend = laufenderAutomodus ? Highsauslastung.Laufend : 0;

                // Gemeldet wird jede Verbesserung des geltenden besten Plans (im Automodus nach Verstößen, dort kann er auch teurer
                // werden) – dieselbe Zahl, die Kachel, Verlauf und Leitstand zeigen.
                Optimierungsergebnis bester = optimierer.BesterStand();
                double kosten = bester.Kosten;
                if (abkuehlsuche is not null && bester.Spiele.Count > 0)
                {
                    abkuehlsuche.Einspielen(bester.Spiele);
                }

                bool besser = letzteKosten < 0 || bester.Verbesserungen != letzteVerbesserungen;
                if (kosten >= 0 && besser)
                {
                    letzteKosten = kosten;
                    letzteVerbesserungen = bester.Verbesserungen;
                    seitVerbesserung.Restart();
                    neu = StandIntern();
                }
            }

            if (neu is not null)
            {
                Verbessert?.Invoke(this, neu);
            }
        }
    }
}
