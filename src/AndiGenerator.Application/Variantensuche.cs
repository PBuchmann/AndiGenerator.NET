// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Concurrent;
using System.Diagnostics;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Application;

/// <summary>
/// Die Suche des normalen Modus (Peter, 15.11.2026; seit 26.11.2026 ein Lauf): Der Automodus mit HiGHS rechnet wie im
/// Expertenmodus mit allen Kernen; daneben beweist HiGHS, was die Einteilung der Staffel bestenfalls erreicht und je
/// Soll-Kriterium „Muss + Kriterium“ (Grenzen und Pläne für die Begründung und den Stern), und spielt Grenzen und Plan ein. Mit <see cref="Weiterrechnen"/> rechnet ein
/// einzelner Lauf von einem gewählten Plan aus weiter (weniger Verstöße, eine Grenze, ein verschobenes Kriterium, länger).
/// </summary>
public sealed class Variantensuche : IDisposable
{
    /// <summary>
    /// Kann-Kriterien, die so hoch wie möglich stehen sollen (Peter, 15./16.12.2026): HiGHS rechnet für sie in Phase 1 zusätzlich
    /// „Pflicht + alle diese Kriterien“; der normale Modus stellt sie danach in die Pflicht, wenn die Pflicht gleich bleibt und die
    /// Wünsche nur wenig steigen (<see cref="Hochstufung"/>), sonst zeigt er den Preis.
    /// </summary>
    public static readonly IReadOnlyList<Kostenkriterium> Hochstufbar = [Kostenkriterium.DreiTageAbstand, Kostenkriterium.ZweiSpieleProWoche];

    /// <summary>So lange wartet der Löser höchstens auf die ersten Ketten der Abkühlsuche.</summary>
    private static readonly TimeSpan ErsteKettenHoechstens = TimeSpan.FromSeconds(10);

    private readonly Staffel staffel;
    private readonly Berechnungsoptionen optionen;
    private readonly Variantenzeiten zeiten;
    private readonly Func<ISchrankenloeser> loeser;
    private readonly Stopwatch uhr = new();
    private readonly Lock sperre = new();
    private readonly List<Suchlauf> laeufe = [];
    private readonly List<Highsrechnung> highs = [];
    private readonly Thread? faden;
    private readonly bool mitAusgleich;
    private readonly int kerne = Environment.ProcessorCount;
    private readonly int? kerneNachBeweis;
    private readonly List<Gruppengrenze> bewieseneGrenzen = [];
    private readonly bool nurBasis;
    private readonly IReadOnlyList<Spiel>? start;
    private readonly Grenzgedaechtnis? gedaechtnis;
    private readonly IReadOnlyDictionary<Kostenkriterium, int>? weiche;
    private int phase;
    private bool loeserRechnet;
    private Gruppenbeweis? beweis;
    private int? schrankeA;
    private int? schrankeB;
    private string highsText = string.Empty;
    private IReadOnlyList<Kostenkriterium> tausch = [];
    private (IReadOnlyList<Spiel> Plan, int? Grenze, bool Erreicht)? amZiel;
    private bool pausiert;
    private TimeSpan gesamt;

    /// <summary>Die Suche soll enden (ein Flag statt eines CancellationTokenSource: der Faden darf das Ende überleben).</summary>
    private volatile bool beendet;

    private Variantensuche(Staffel staffel, Berechnungsoptionen optionen, Variantenzeiten zeiten, Func<ISchrankenloeser>? loeser)
    {
        this.staffel = staffel with { BestehenderSpielplan = Vorrunde.Festhalten(staffel, optionen, null) };
        this.optionen = optionen;
        this.zeiten = zeiten;
        this.loeser = loeser ?? (() => Cpsatbruecke.FuerKerne(this.kerne, sparsam: this.kerneNachBeweis is not null));
        gesamt = zeiten.Gesamt;
        uhr.Start();
    }

    private Variantensuche(Staffel staffel, Berechnungsoptionen optionen, Variantenzeiten zeiten, Func<ISchrankenloeser>? loeser, bool mitSuche, bool ausgleich = false, int? kerne = null, bool nurBasis = false, IReadOnlyList<Spiel>? start = null, IReadOnlyDictionary<Kostenkriterium, int>? weiche = null, int? kerneNachBeweis = null, Grenzgedaechtnis? gedaechtnis = null)
        : this(staffel, optionen, zeiten, loeser)
    {
        this.start = start is { Count: > 0 } ? start : null;
        this.weiche = weiche is { Count: > 0 } ? weiche : null;
        mitAusgleich = ausgleich;
        this.kerne = Math.Max(1, kerne ?? Environment.ProcessorCount);
        this.kerneNachBeweis = kerneNachBeweis;
        this.nurBasis = nurBasis;
        this.gedaechtnis = gedaechtnis;
        if (mitSuche)
        {
            faden = new Thread(Suchen) { IsBackground = true, Name = "Variantensuche" };
            faden.Start();
        }
    }

    /// <summary>Holt oder setzt einen Wert, der angibt, ob die Suche angehalten ist.</summary>
    public bool Pausiert
    {
        get => pausiert;
        set
        {
            lock (sperre)
            {
                pausiert = value;
                if (value)
                {
                    uhr.Stop();
                }
                else
                {
                    uhr.Start();
                }

                foreach (Suchlauf l in laeufe)
                {
                    l.Anhalten(value);
                }
            }
        }
    }

    /// <summary>Startet die Suche nach Varianten (HiGHS, dann die Läufe des Automodus).</summary>
    /// <param name="staffel">Die Staffel (mit Einteilung und Grenzen des Klassenleiters).</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="zeiten">Die Zeiten, oder <c>null</c> für <see cref="Variantenzeiten.Standard"/>.</param>
    /// <param name="loeser">Der Löser für HiGHS, oder <c>null</c> für CP-SAT bzw. HiGHS (<see cref="Cpsatbruecke.FuerKerne"/>).</param>
    /// <returns>Die laufende Suche.</returns>
    /// <param name="ausgleich">Ob der Hauptlauf nach Pflicht und Wünschen einen ausgewogenen Plan sucht (<see cref="Ausgleich"/>).</param>
    /// <param name="kerne">So viele Kerne für den Hauptlauf, oder <c>null</c> für alle.</param>
    /// <param name="nurBasis">Ob HiGHS nur die Einteilung der Staffel rechnet (ohne „Muss + Kriterium“ und Hochstufen).</param>
    /// <param name="start">Ein Startplan für den Hauptlauf und HiGHS, oder <c>null</c>.</param>
    /// <param name="weiche">
    /// Weiche Grenzen des Hauptlaufs (Verstöße darüber zählen nach B und vor dem übrigen C; <see cref="Schwerpunktsuche"/>: die
    /// Kriterien, die ein Schwerpunkt „nur wenn gratis“ bzw. „wie einen Wunsch“ drückt), oder <c>null</c>.
    /// </param>
    /// <param name="kerneNachBeweis">
    /// So viele Fäden hat die Abkühlsuche, sobald der beste Wert bei Koppeln und Serien bewiesen ist; bis dahin rechnet auch CP-SAT sparsam
    /// (<see cref="Cpsatbruecke.FuerKerne"/>). <c>null</c>: immer gleich viele.
    /// </param>
    /// <param name="gedaechtnis">Was frühere Läufe bewiesen haben, oder <c>null</c>.</param>
    public static Variantensuche Starten(Staffel staffel, Berechnungsoptionen optionen, Variantenzeiten? zeiten = null, Func<ISchrankenloeser>? loeser = null, bool ausgleich = false, int? kerne = null, bool nurBasis = false, IReadOnlyList<Spiel>? start = null, IReadOnlyDictionary<Kostenkriterium, int>? weiche = null, int? kerneNachBeweis = null, Grenzgedaechtnis? gedaechtnis = null)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        return new Variantensuche(staffel, optionen, zeiten ?? Variantenzeiten.Standard, loeser, mitSuche: true, ausgleich, kerne, nurBasis, start, weiche, kerneNachBeweis, gedaechtnis);
    }

    /// <summary>Rechnet von einem Plan aus mit einem Lauf weiter (alle Kerne).</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="auftrag">Was der Lauf tun soll.</param>
    /// <param name="zeiten">Die Zeiten, oder <c>null</c> für <see cref="Variantenzeiten.Standard"/>.</param>
    /// <param name="art">Die Art des Laufs (<see cref="Laufart.Basis"/>: Einteilung änderbar wie beim Hauptlauf).</param>
    /// <param name="kerne">So viele Kerne, oder <c>null</c> für alle bis auf einen.</param>
    /// <param name="ohneEnde">Ob der Lauf erst nach der Dauer endet (sonst früher, wenn Ausgleich oder „weniger“ nichts mehr finden).</param>
    /// <returns>Die laufende Suche mit einem Lauf.</returns>
    public static Variantensuche Weiterrechnen(Staffel staffel, Berechnungsoptionen optionen, Suchauftrag auftrag, Variantenzeiten? zeiten = null, Laufart art = Laufart.Auftrag, int? kerne = null, bool ohneEnde = false)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(auftrag);
        var suche = new Variantensuche(staffel, optionen, zeiten ?? Variantenzeiten.Standard, null, mitSuche: false);
        lock (suche.sperre)
        {
            suche.phase = 1;
            suche.gesamt = auftrag.Dauer;
            suche.laeufe.Add(new Suchlauf(suche.staffel, optionen, auftrag, Math.Max(1, kerne ?? (Environment.ProcessorCount - 1)), Stufenschranke.Linien, suche.zeiten, ende: !ohneEnde && (auftrag.Weniger is not null || auftrag.Ausgleich)) { Art = art });
        }

        return suche;
    }

    /// <summary>Der Stand der Suche.</summary>
    /// <returns>Phase, Grenzen aus HiGHS und je Lauf der beste Plan.</returns>
    public Suchstand Stand()
    {
        lock (sperre)
        {
            Laufstand[] staende = [.. laeufe.Select(l => l.Stand())];
            bool fertig = phase == 2 || (phase == 1 && faden is null && staende.All(s => s.Fertig));
            return new Suchstand(fertig ? 2 : phase, uhr.Elapsed, gesamt, schrankeA, schrankeB, highsText, tausch, staende, pausiert)
            {
                LoeserRechnet = loeserRechnet,
                Beweis = beweis,
                Grenzen = [.. bewieseneGrenzen],
                Highs = [.. highs.Select(h => h.Stand())],
            };
        }
    }

    /// <summary>Was die Abkühlsuche des Hauptlaufs gerade tut.</summary>
    /// <returns>Zahlen und Arbeitsstände, oder <c>null</c>, solange sie nicht rechnet.</returns>
    public Suchbewegung? Bewegung()
    {
        lock (sperre)
        {
            return Basislaeufe().Select(l => l.Bewegung()).FirstOrDefault(b => b is not null);
        }
    }

    /// <summary>
    /// Ändert die Einteilung der Kriterien im laufenden Hauptlauf (Peter, 29.11.2026: im normalen Modus verschieben, nicht
    /// gespeichert); die übrigen Läufe und die Rechnungen von HiGHS bleiben, wie sie sind.
    /// </summary>
    /// <param name="neu">Die neue Einteilung.</param>
    /// <param name="plan">Ein Plan, der zur neuen Einteilung passt (z. B. von HiGHS „Pflicht + Kriterium“), oder <c>null</c>.</param>
    public void EinteilungAendern(Stufeneinteilung neu, IReadOnlyList<Spiel>? plan = null)
    {
        ArgumentNullException.ThrowIfNull(neu);
        foreach (Suchlauf l in Basislaeufe())
        {
            l.EinteilungAendern(neu, plan);
        }
    }

    /// <summary>
    /// Ändert die Grenzen je Kriterium im laufenden Hauptlauf (Peter, 30.11.2026: „höchstens“ im normalen Modus, nicht
    /// gespeichert): Jeder Verstoß darüber zählt wie ein harter Fehler, wie im Automodus des Expertenmodus.
    /// </summary>
    /// <param name="neu">Je Kriterium die Grenze (leer: keine).</param>
    public void GrenzenAendern(IReadOnlyDictionary<Kostenkriterium, int> neu)
    {
        ArgumentNullException.ThrowIfNull(neu);
        foreach (Suchlauf l in Basislaeufe())
        {
            l.GrenzenAendern(neu);
        }
    }

    /// <summary>
    /// Spielt einen Plan in den laufenden Hauptlauf ein (Peter, 15.12.2026: nach einem gescheiterten Grenzversuch rechnet die
    /// Suche vom Plan davor weiter); er gilt, wenn er nach der Einteilung besser ist als der jetzige.
    /// </summary>
    /// <param name="plan">Der Plan.</param>
    /// <param name="herkunft">Woher er kommt (Protokoll).</param>
    public void PlanEinspielen(IReadOnlyList<Spiel> plan, string herkunft)
    {
        ArgumentNullException.ThrowIfNull(plan);
        foreach (Suchlauf l in Basislaeufe())
        {
            l.PlanEinspielen(plan, herkunft);
        }
    }

    /// <summary>
    /// Lässt den Hauptlauf länger rechnen (Peter, 30.11.2026: von allein, solange sich Weiterrechnen lohnt, oder auf Wunsch);
    /// ab jetzt, wenn er schon länger rechnet als geplant.
    /// </summary>
    /// <param name="mehr">So viel länger.</param>
    public void Verlaengern(TimeSpan mehr)
    {
        foreach (Suchlauf l in Basislaeufe())
        {
            l.Verlaengern(mehr);
        }

        lock (sperre)
        {
            gesamt = (gesamt > uhr.Elapsed ? gesamt : uhr.Elapsed) + mehr;
        }
    }

    /// <summary>
    /// Versucht im laufenden Hauptlauf bei einem Kriterium Schritt für Schritt weniger Verstöße, ohne Nachteil für Pflicht und
    /// Wünsche (Peter, 29.11.2026: „verringern“ im normalen Modus); die Suche rechnet dafür länger.
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="mehr">So viel länger rechnet die Suche (ab jetzt, wenn sie schon länger rechnet als geplant).</param>
    public void Verringern(Kostenkriterium k, TimeSpan mehr)
    {
        foreach (Suchlauf l in Basislaeufe())
        {
            l.Verringern(k, mehr);
        }

        lock (sperre)
        {
            gesamt = (gesamt > uhr.Elapsed ? gesamt : uhr.Elapsed) + mehr;
        }
    }

    /// <summary>Beendet die Suche (alle Läufe).</summary>
    public void Beenden()
    {
        beendet = true;
        Suchlauf[] alle;
        lock (sperre)
        {
            alle = [.. laeufe];
        }

        foreach (Suchlauf l in alle)
        {
            l.Beenden();
        }

        faden?.Join(TimeSpan.FromSeconds(30));
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Beenden();
        lock (sperre)
        {
            foreach (Suchlauf l in laeufe)
            {
                l.Dispose();
            }
        }
    }

    private Suchlauf[] Basislaeufe()
    {
        lock (sperre)
        {
            return beendet ? [] : [.. laeufe.Where(l => l.Art == Laufart.Basis)];
        }
    }

    /// <summary>Zählt die Verstöße eines Plans je Kriterium.</summary>
    private double[] Anzahlen(IReadOnlyList<Spiel> plan) =>
        Stufeneinteilung.Anzahlen(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, optionen)).Anzahl;

    private Stufenwert Zaehlen(Stufeneinteilung e, IReadOnlyList<Spiel> plan) =>
        e.Zaehlen(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, optionen));

    private void Abbrechen()
    {
        if (beendet)
        {
            throw new OperationCanceledException();
        }
    }

    /// <summary>
    /// Übernimmt eine bewiesene Grenze sofort in den Stand (22.12.2026; vorher erst, wenn HiGHS mit Wünschen und Feinschliff ganz
    /// fertig war), damit die Anzeige sie gleich „bestmöglich“ nennt.
    /// </summary>
    private void SchrankenMelden(Schrankenfortschritt f)
    {
        lock (sperre)
        {
            schrankeA = f.Zwischenbericht?.SchrankeA ?? f.SchrankeA ?? schrankeA;
            schrankeB = f.Zwischenbericht?.SchrankeB ?? schrankeB;
            beweis = f.Beweis ?? beweis;
            if (f.Grenze is { } grenze && !bewieseneGrenzen.Exists(g => g.GleicheGruppe(grenze) && g.Wert >= grenze.Wert))
            {
                bewieseneGrenzen.RemoveAll(grenze.GleicheGruppe);
                bewieseneGrenzen.Add(grenze);
            }

            // Mit den Vorgaben zusammen gerechnet: So viele Wünsche bleiben mindestens offen.
            (IReadOnlyDictionary<Kostenkriterium, int>? gewichte, int wert) = f.Beweis is { } b ? (b.Gewichte, b.Wert) : (f.Grenze?.Gewichte, f.Grenze?.Wert ?? 0);
            if (gewichte?.Values.Contains(Stufeneinteilung.Vorangewicht) == true)
            {
                schrankeB = Math.Max(schrankeB ?? 0, wert / Stufeneinteilung.Vorangewicht);
            }

            // Pflicht und Wünsche stehen, auch wenn der Löser noch feilt.
            if (f.Zwischenbericht is not null && nurBasis)
            {
                phase = Math.Max(phase, 1);
            }
        }
    }

    /// <summary>
    /// Ob ein Plan bei dem, was nach Pflicht und Wünschen kommt, die bewiesene Grenze erreicht, mit bestmöglicher Pflicht und bestmöglichen
    /// Wünschen. Jeder Plan wird je Grenze nur einmal gezählt.
    /// </summary>
    private bool AmZiel(Stufeneinteilung einteilung, IReadOnlyList<Spiel> plan)
    {
        Gruppengrenze? vorn;
        int? pflicht;
        int? wuensche;
        lock (sperre)
        {
            vorn = bewieseneGrenzen.Find(g => g.Art == Grenzart.Vorn);
            pflicht = schrankeA;
            wuensche = einteilung.B.Count == 0 ? 0 : schrankeB;
            if (amZiel is { } alt && ReferenceEquals(alt.Plan, plan) && alt.Grenze == vorn?.Wert)
            {
                return alt.Erreicht;
            }
        }

        bool erreicht = false;
        if (vorn is not null && plan.Count > 0)
        {
            Planbewertung bewertung = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, optionen);
            Stufenwert w = einteilung.Zaehlen(bewertung);
            double[] anzahl = Stufeneinteilung.Anzahlen(bewertung).Anzahl;
            erreicht = w.Harte == 0 && w.A <= pflicht && (einteilung.B.Count == 0 || w.B <= wuensche)
                && vorn.Gewichte.Sum(g => g.Value * (int)Math.Round(anzahl[(int)g.Key])) <= vorn.Wert;
        }

        lock (sperre)
        {
            amZiel = (plan, vorn?.Wert, erreicht);
        }

        return erreicht;
    }

    private void Suchen()
    {
        try
        {
            SuchenIntern();
        }
        catch (OperationCanceledException)
        {
            // Beendet.
        }
        finally
        {
            lock (sperre)
            {
                if (phase < 1)
                {
                    phase = 1;
                }
            }
        }
    }

    private void SuchenIntern()
    {
        Stufeneinteilung basis = Stufeneinteilung.FuerStaffel(staffel);
        IReadOnlyDictionary<Kostenkriterium, int> grenzen = Kriteriengrenzen.Lesen(staffel.Kriteriengrenzen);

        // Der Hauptlauf ist der Automodus mit HiGHS wie im Expertenmodus (Peter, 26.11.2026: gleich lang gemessen war er bei den
        // Kann-Kriterien besser als mehrere Läufe mit Tausch, „weniger“ und Kette – R21 C 293 statt 348). Er beginnt sofort mit
        // allen Kernen; HiGHS rechnet daneben und spielt Grenzen und Plan ein, sobald es fertig ist. Abwägungen zeigt danach der
        // Stern.
        Suchlauf haupt;
        lock (sperre)
        {
            Abbrechen();
            haupt = new Suchlauf(staffel, optionen, new Suchauftrag(basis, grenzen, null, start, null, null, zeiten.Gesamt, weiche) { Ausgleich = mitAusgleich }, kerne, Stufenschranke.Linien, zeiten, ende: false, abkuehlen: nurBasis) { Art = Laufart.Basis, KerneNachBeweis = kerneNachBeweis ?? 0 };
            haupt.Anhalten(pausiert);
            laeufe.Add(haupt);
        }

        // Den Feinschliff macht die Abkühlsuche; der Löser rechnet nur Pflicht und Wünsche (Peter, 24.12.2026: Seine Fäden nahmen ihr sonst
        // die Kerne, und sie kommt viel weiter).
        bool abkuehlen = nurBasis && Abkuehlsuche.Passt(optionen);

        // Phase 1: HiGHS für die Basis und je B-Kriterium „A + Kriterium“, gleichzeitig.
        var szenarien = new List<(Kostenkriterium? K, Stufeneinteilung E, Stufe? Hoch)> { (null, basis, null) };
        bool mitHighs = Stufenschranke.Verfuegbar && Ligaschranke.Unbekannt(staffel, optionen) is not null;
        if (mitHighs && !nurBasis)
        {
            // Kann-Kriterien so hoch wie möglich (Peter, 16.12.2026, nach andigen ablauf): alle zusammen als Pflicht versuchen, in
            // jeder Klasse. Das Szenario kommt vor den B-Kriterien dran – sonst begann es bei wenigen Kernen erst nach
            // HighsHoechstens und endete sofort ohne Plan.
            Kostenkriterium[] hoch = [.. Hochstufbar.Where(k => basis.StufeVon(k) == Stufe.C)];
            if (hoch.Length > 0)
            {
                szenarien.Add((null, hoch.Aggregate(basis, (e, k) => e.Einstufen(k, Stufe.A)).Vervollstaendigt(), Stufe.A));
            }

            szenarien.AddRange(basis.B.Where(Stufeneinteilung.HatAnzahl).Select(k => ((Kostenkriterium?)k, basis.Einstufen(k, Stufe.A).Vervollstaendigt(), (Stufe?)null)));
        }

        var berichte = new Schrankenbericht?[szenarien.Count];
        if (mitHighs)
        {
            Highsrechnung[] rechnungen = [.. szenarien.Select(x => new Highsrechnung(x.K, x.Hoch))];
            lock (sperre)
            {
                highs.AddRange(rechnungen);
            }

            // Die Einteilung der Staffel rechnet HiGHS wie im Automodus des Expertenmodus nebenher (mit Varianten, Stufe C und
            // Feinschliff) und spielt Grenzen und Zwischenpläne sofort ein; die Teilneuplanung wartet, bis Stufe A fertig ist.
            // Die Rechnungen „Muss + Kriterium“ (für Begründung und Stern) laufen daneben, höchstens bis HighsHoechstens.
            haupt.HighsVorrangSetzen(true);

            // Der Reihe nach (ohne Puffern): Parallel.For teilt den Bereich in Blöcke, dann begänne ein hinteres Szenario vor einem vorderen.
            var reihe = Partitioner.Create(Enumerable.Range(0, szenarien.Count), EnumerablePartitionerOptions.NoBuffering);
            Parallel.ForEach(reihe, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(szenarien.Count, kerne / 2)) }, i =>
            {
                if (i == 0)
                {
                    // Zuerst hat die Abkühlsuche alle Kerne (31.12.2026): Nach ein paar Sekunden ist ihr Plan so gut wie der des Lösers nach ein, zwei
                    // Minuten, und er beginnt gleich damit.
                    while (abkuehlen && !beendet && uhr.Elapsed < ErsteKettenHoechstens && !haupt.ErsteKettenFertig())
                    {
                        Thread.Sleep(50);
                    }

                    Volatile.Write(ref loeserRechnet, true);

                    // Neben der Abkühlsuche senkt der Löser die Vorgaben sofort (Peter, 27.12.2026, auch ohne Koppeln: In der 4. Kreisklasse
                    // blieb sie je nach Lauf bei 3 bis 9 zu engen Abständen und Serien stehen, mit ihm ist es einer). Den Feinschliff beginnt
                    // er erst, wenn sie stehen bleibt: Solange sie selbst vorankommt, nähme er ihr nur Rechenzeit.
                    // Bei „zusammen/im Wechsel mit“ senkt der Löser alles nach der Pflicht zusammen (Meinlwertung): Allein kam sie dort kaum voran.
                    Kostenkriterium[] vorgaben = [.. weiche?.Keys ?? []];
                    IReadOnlyList<IReadOnlyList<Kostenkriterium>> danach = Loesergruppen.Nach(szenarien[0].E, vorgaben);
                    Stufeneinteilung fuerLoeser = szenarien[0].E;
                    if (abkuehlen)
                    {
                        (fuerLoeser, danach) = Loesergruppen.MitWuenschen(fuerLoeser, danach);
                    }

                    bool zusammen = fuerLoeser.Voran.Count > 0;
                    Stufeneinteilung geloest = fuerLoeser;
                    Schrankenbericht b0 = Ligaschranke.Berechnen(
                        staffel,
                        optionen,
                        loeser(),
                        Stufenschranke.ZeitJeStufe,
                        fuerLoeser,
                        f =>
                        {
                            if (zusammen && f.Zwischenbericht is { } bericht)
                            {
                                // Die Wünsche sind dort noch nicht gerechnet, ihre Grenze kommt mit dem Beweis.
                                f = f with { Zwischenbericht = bericht with { SummeB = null } };
                            }

                            if (f.NurGrenzen)
                            {
                                Volatile.Write(ref loeserRechnet, false);
                            }

                            rechnungen[0].Melden(f);
                            SchrankenMelden(f);
                            haupt.HighsMelden(f);
                        },
                        startplan: () => haupt.Stand().Plan,
                        aufhoeren: () => beendet || haupt.Stand().Fertig,
                        laufzeit: Stufenschranke.Laufzeit,
                        mitStufeC: !abkuehlen,
                        danach: danach,
                        zuerst: Loesergruppen.Zuerst(grenzen),
                        feinschliffBeginnt: abkuehlen && !szenarien[0].E.WieMeinl ? haupt.AbkuehlenStehtGeblieben : null,
                        gedaechtnis: gedaechtnis,
                        amZiel: () => AmZiel(geloest, haupt.Stand().Plan));
                    Volatile.Write(ref loeserRechnet, false);
                    b0 = zusammen ? b0 with { SummeB = null } : b0;
                    berichte[0] = b0;
                    rechnungen[0].Fertig(b0);
                    haupt.BerichtEinspielen(b0);
                    haupt.HighsVorrangSetzen(false);
                    return;
                }

                berichte[i] = Ligaschranke.Berechnen(
                    staffel,
                    optionen,
                    loeser(),
                    Stufenschranke.ZeitJeStufe,
                    szenarien[i].E,
                    rechnungen[i].Melden,
                    aufhoeren: () => beendet || uhr.Elapsed >= zeiten.HighsHoechstens,
                    laufzeit: Stufenschranke.Laufzeit,
                    mitVarianten: false,
                    mitStufeC: false);
                rechnungen[i].Fertig(berichte[i]!);
            });
        }

        Abbrechen();
        IReadOnlyList<Spiel>? basisplan = berichte[0] is { Plan.Count: > 0 } b0 ? b0.Plan : null;

        // Tausch: ein Soll-Kriterium wird als Muss seltener verletzt, aber nur gegen andere Soll-Kriterien (für die Begründung).
        var tauschKandidaten = new List<Kostenkriterium>();
        if (basisplan is not null)
        {
            double[] a0 = Anzahlen(basisplan);
            Stufenwert w0 = Zaehlen(basis, basisplan);
            for (int i = 1; i < szenarien.Count; i++)
            {
                if (szenarien[i].K is not Kostenkriterium k || szenarien[i].Hoch is not null || berichte[i] is not { Plan.Count: > 0 } bi)
                {
                    continue;
                }

                double[] ai = Anzahlen(bi.Plan);
                Stufenwert wi = Zaehlen(basis, bi.Plan);
                if (a0[(int)k] - ai[(int)k] > 0 && wi.Harte <= w0.Harte && wi.A <= w0.A && !basis.A.Concat(basis.B).All(x => x == k || ai[(int)x] <= a0[(int)x]))
                {
                    tauschKandidaten.Add(k);
                }
            }
        }

        lock (sperre)
        {
            schrankeA = berichte[0]?.SchrankeA ?? schrankeA;
            schrankeB = berichte[0]?.SchrankeB ?? schrankeB;
            tausch = tauschKandidaten;
            highsText = mitHighs ? $"{uhr.Elapsed.TotalSeconds:0}" : string.Empty;
            phase = 1;
        }

        haupt.Warten(() => beendet);

        lock (sperre)
        {
            phase = 2;
        }
    }

    /// <summary>Eine Rechnung von HiGHS in Phase 1 (Fortschritt und Zwischenpläne für die Anzeige).</summary>
    /// <param name="kriterium">Das B-Kriterium „als Pflicht“, oder <c>null</c> für die Basis.</param>
    /// <param name="hoch">Bei einem Kann-Kriterium, das hochgestuft werden soll, die Stufe des Versuchs; sonst <c>null</c>.</param>
    private sealed class Highsrechnung(Kostenkriterium? kriterium, Stufe? hoch)
    {
        private readonly Lock sperre = new();
        private string schritt = "beginnt";
        private double anteil;
        private bool fertig;
        private int? a;
        private int? b;
        private IReadOnlyList<Spiel> plan = [];

        public void Melden(Schrankenfortschritt f)
        {
            lock (sperre)
            {
                if ((f.Plan ?? f.Zwischenbericht?.Plan) is { Count: > 0 } neu)
                {
                    plan = neu;
                }

                if (f.NurPlan)
                {
                    return;
                }

                schritt = f.Text;
                anteil = f.Schritte > 0 ? Math.Clamp((double)f.Schritt / f.Schritte, 0, 1) : anteil;
                a = f.Zwischenbericht?.SchrankeA ?? f.SchrankeA ?? a;
                b = f.Zwischenbericht?.SchrankeB ?? b;
            }
        }

        public void Fertig(Schrankenbericht bericht)
        {
            lock (sperre)
            {
                fertig = true;
                anteil = 1;
                a = bericht.SchrankeA ?? a;
                b = bericht.SchrankeB ?? b;
                plan = bericht.Plan.Count > 0 ? bericht.Plan : plan;
            }
        }

        public Highsstand Stand()
        {
            lock (sperre)
            {
                return new Highsstand(kriterium, schritt, anteil, fertig, a, b, plan) { Hoch = hoch };
            }
        }
    }

    /// <summary>Ein Lauf des Automodus mit Teilneuplanung, auf einem eigenen Faden.</summary>
    private sealed class Suchlauf : IDisposable
    {
        /// <summary>Findet die Abkühlsuche so lange nichts Besseres, hilft der Löser auch beim Feinschliff.</summary>
        private static readonly TimeSpan Stehzeit = TimeSpan.FromSeconds(60);

        private readonly Suchauftrag auftrag;
        private readonly Staffel laufStaffel;
        private readonly Berechnungsoptionen laufOptionen;
        private readonly Variantenzeiten laufZeiten;
        private readonly Dictionary<Kostenkriterium, int> verringert = [];
        private readonly Inseloptimierer optimierer;
        private readonly Lock teilneuplanerSperre = new();
        private readonly Func<Stufeneinteilung, Teilneuplaner>? teilneuplanerBauen;
        private readonly Kette? kette;
        private readonly Stopwatch uhr = new();
        private readonly Thread faden;
        private readonly Ausgleich? ausgleich;
        private readonly TimeSpan ausgleichEndetAb;
        private readonly CancellationTokenSource ende = new();
        private readonly bool endetMitGrenze;
        private readonly bool mitAbkuehlen;
        private readonly int laufKerne;
        private Teilneuplaner? teilneuplaner;
        private Abkuehlsuche? abkuehlsuche;
        private Stufeneinteilung abkuehleinteilung;
        private volatile Herausforderung? herausforderung;
        private long dauer;
        private bool gestartet;
        private volatile bool fertig;
        private volatile bool vorrang;
        private long abgekuehlt;
        private bool stehtGeblieben;
        private volatile bool bewiesen;

        public Suchlauf(Staffel staffel, Berechnungsoptionen optionen, Suchauftrag auftrag, int kerne, int linien, Variantenzeiten zeiten, bool ende, bool abkuehlen = false)
        {
            this.auftrag = auftrag;
            endetMitGrenze = ende;
            Staffel s = staffel with { BestehenderSpielplan = Vorrunde.Festhalten(staffel, optionen, auftrag.Start) };
            laufStaffel = s;
            laufOptionen = optionen;
            laufZeiten = zeiten;
            dauer = auftrag.Dauer.Ticks;
            mitAbkuehlen = abkuehlen && Abkuehlsuche.Passt(optionen);
            abkuehleinteilung = auftrag.Einteilung;
            laufKerne = Math.Max(1, kerne);
            Optimierungseinstellungen e = Optimierungseinstellungen.Standard with
            {
                Automodus = true,
                AutoStufen = auftrag.Einteilung,
                Kerne = kerne,
                Startplan = auftrag.Start is { Count: > 0 } p ? p : null,

                // Die Abkühlsuche hat nach Sekunden gute Pläne; während der Basisoptimierung der Inseln zeigte das Programm sie nicht (31.12.2026).
                AutoOhneGrundlauf = mitAbkuehlen,
            };
            optimierer = new Inseloptimierer(s, optionen, e);
            optimierer.GrenzenSetzen(auftrag.Grenzen);
            if (auftrag.WeicheGrenzen is { Count: > 0 } weiche)
            {
                optimierer.WeicheGrenzenSetzen(weiche, weiche.Keys);
            }

            if (auftrag.SchrankeA is not null || auftrag.SchrankeB is not null)
            {
                optimierer.HighsEinspielen(auftrag.Start ?? [], auftrag.SchrankeA, auftrag.SchrankeB);
            }

            if (auftrag.Weniger is Kostenkriterium k)
            {
                // Im Variantenlauf zuerst wie die Basis rechnen, dann Schritt für Schritt weniger; von einem gewählten Plan aus sofort.
                TimeSpan vorlauf = ende ? TimeSpan.FromSeconds(15) : TimeSpan.FromTicks(Math.Min(zeiten.Vorlauf.Ticks, auftrag.Dauer.Ticks / 2));
                herausforderung = new Herausforderung(s, optionen, k, zeiten.Schritt, zeiten.Schrittzeit, vorlauf, auftrag.WeicheGrenzen);
            }
            else if (auftrag.Kette is { Count: > 0 } folge)
            {
                TimeSpan vorlauf = TimeSpan.FromTicks(Math.Min(zeiten.Vorlauf.Ticks, auftrag.Dauer.Ticks / 3));
                kette = new Kette(s, optionen, folge, zeiten.Schritt, zeiten.Schrittzeit, vorlauf, auftrag.WeicheGrenzen);
            }
            else if (auftrag.Ausgleich && !mitAbkuehlen)
            {
                // Nicht neben der Abkühlsuche: Sie senkt die gewichtete Summe. Die Grenzen je Kriterium verwarfen ihre besseren Pläne,
                // sobald eines darüber lag (Peter, 24.12.2026: Jeder zweite Lauf blieb bei schlechten Plänen stehen).

                // Ein ausgewogener Plan von allein (Peter, 29.11.2026): erst Pflicht und Wünsche wie eingeteilt, dann der Ausgleich;
                // von einem gewählten Plan aus (verringern in der Bewertung) gleich, und dann endet der Lauf, sobald nichts mehr zu holen
                // ist. Beim Rechnen beginnt nach dem Ende eine neue Runde (der Plan wird weiter besser).
                TimeSpan vorlauf = ende ? TimeSpan.FromSeconds(3) : zeiten.Vorlauf;
                ausgleich = new Ausgleich(s, optionen, auftrag.Einteilung, zeiten.Schrittzeit / 2, vorlauf, runden: !ende);
                ausgleichEndetAb = ende ? TimeSpan.Zero : TimeSpan.MaxValue;
                foreach (Kostenkriterium b in auftrag.Bevorzugt)
                {
                    ausgleich.Bevorzugen(b);
                }

                if (auftrag.WeicheGrenzen is { Count: > 0 } vorgabe)
                {
                    ausgleich.Vorgeben(vorgabe);
                }
            }

            if (Stufenschranke.Verfuegbar)
            {
                teilneuplanerBauen = e => new Teilneuplaner(optimierer, s, optionen, new Highsbruecke(), e, null, () => vorrang, arbeiter: Math.Max(1, kerne / (mitAbkuehlen ? 8 : 2)), linienloeser: Stufenschranke.Linienloeser, linien: linien);
                teilneuplaner = teilneuplanerBauen(auftrag.Einteilung);
            }

            faden = new Thread(Rechnen) { IsBackground = true, Name = "Suchlauf" };
            faden.Start();
        }

        public Laufart Art { get; init; } = Laufart.Auftrag;

        /// <summary>Holt, wie viele Fäden die Abkühlsuche mindestens hat, sobald der Beweis da ist (<see cref="Starten"/>).</summary>
        public int KerneNachBeweis { get; init; }

        /// <summary>
        /// Übernimmt eine geänderte Einteilung (Peter, 29.11.2026: Kriterien im normalen Modus verschieben) wie der Automodus des
        /// Expertenmodus: ohne Neustart, die Teilneuplanung beginnt mit der neuen Einteilung neu.
        /// </summary>
        /// <param name="neu">Die neue Einteilung.</param>
        /// <param name="plan">Ein Plan, der dazu passt, oder <c>null</c>.</param>
        public void EinteilungAendern(Stufeneinteilung neu, IReadOnlyList<Spiel>? plan)
        {
            ausgleich?.EinteilungAendern(neu);
            optimierer.EinteilungAendern(neu);

            if (plan is { Count: > 0 })
            {
                optimierer.PlanEinspielen(plan, "HiGHS: Vorrang nach dem Verschieben", inselnNachziehen: true);
            }

            lock (teilneuplanerSperre)
            {
                abkuehleinteilung = neu;
                if (teilneuplanerBauen is null || fertig || ende.IsCancellationRequested)
                {
                    return;
                }

                teilneuplaner?.Dispose();
                teilneuplaner = teilneuplanerBauen(neu);
                if (gestartet)
                {
                    teilneuplaner.Starten();
                    AbkuehlenStarten();
                }
            }
        }

        /// <summary>Übernimmt geänderte Grenzen je Kriterium ohne Neustart (wie der Automodus des Expertenmodus).</summary>
        /// <param name="neu">Je Kriterium die Grenze.</param>
        public void GrenzenAendern(IReadOnlyDictionary<Kostenkriterium, int> neu) => optimierer.GrenzenSetzen(neu);

        /// <summary>Spielt einen Plan ein (er gilt, wenn er besser ist).</summary>
        /// <param name="plan">Der Plan.</param>
        /// <param name="herkunft">Woher er kommt.</param>
        public void PlanEinspielen(IReadOnlyList<Spiel> plan, string herkunft) => optimierer.PlanEinspielen(plan, herkunft, inselnNachziehen: true);

        /// <summary>Legt fest, ob die Teilneuplanung auf HiGHS wartet (bis Stufe A fertig ist).</summary>
        /// <param name="warten">Ob sie wartet.</param>
        public void HighsVorrangSetzen(bool warten) => vorrang = warten;

        /// <summary>Ob jeder Kern der Abkühlsuche seinen ersten Versuch beendet hat.</summary>
        /// <returns><c>true</c>, wenn der Löser beginnen kann.</returns>
        public bool ErsteKettenFertig() => !mitAbkuehlen || (Bewegung() is { } b && b.Versuche.Count >= b.Kerne.Count);

        /// <summary>Ob die Abkühlsuche schon einmal so lange (<see cref="Stehzeit"/>) keinen besseren Plan mehr fand.</summary>
        /// <returns><c>true</c> ab dem ersten Mal.</returns>
        public bool AbkuehlenStehtGeblieben() => stehtGeblieben |= uhr.Elapsed.Ticks - Interlocked.Read(ref abgekuehlt) >= Stehzeit.Ticks;

        /// <summary>Wie im Automodus des Expertenmodus: Grenzen, Zwischenbericht und Zwischenpläne von HiGHS sofort einspielen.</summary>
        /// <param name="f">Der Fortschritt von HiGHS.</param>
        public void HighsMelden(Schrankenfortschritt f)
        {
            if (f.Beweis is not null)
            {
                bewiesen = true;
                lock (teilneuplanerSperre)
                {
                    abkuehlsuche?.Aktiv = Kettenkerne();
                }
            }

            if (f.AFertig)
            {
                vorrang = false;
            }

            if (f.NurPlan)
            {
                if (f.Plan is { Count: > 0 } neu)
                {
                    optimierer.PlanEinspielen(neu, $"HiGHS ({f.Text})");
                    lock (teilneuplanerSperre)
                    {
                        abkuehlsuche?.Glaetten(neu);
                    }
                }

                return;
            }

            if (f.Zwischenbericht is { } bericht)
            {
                BerichtEinspielen(bericht);
            }

            if (f.SchrankeA is int a)
            {
                optimierer.HighsEinspielen([], a, null);
            }

            if (f.Plan is { Count: > 0 } plan)
            {
                optimierer.PlanEinspielen(plan, $"Zwischenplan aus HiGHS (vor {f.Text})", inselnNachziehen: true);
            }
        }

        /// <summary>Schranke und Plan von HiGHS einspielen, dazu seine Varianten.</summary>
        /// <param name="bericht">Der Bericht.</param>
        public void BerichtEinspielen(Schrankenbericht bericht)
        {
            optimierer.HighsEinspielen(bericht.Plan, bericht.SchrankeA, bericht.SchrankeB);
            foreach (Planalternative alternative in bericht.Alternativen ?? [])
            {
                optimierer.PlanEinspielen(alternative.Plan, "Alternative aus HiGHS", inselnNachziehen: true);
            }
        }

        public void Anhalten(bool angehalten)
        {
            optimierer.Pausiert = angehalten;
            lock (teilneuplanerSperre)
            {
                abkuehlsuche?.Pausiert = angehalten;
            }

            if (angehalten)
            {
                uhr.Stop();
            }
            else if (!fertig)
            {
                uhr.Start();
            }
        }

        public Suchbewegung? Bewegung() => abkuehlsuche?.Bewegung();

        public Laufstand Stand()
        {
            Herausforderung? h = herausforderung;
            Suchauftrag jetzt = auftrag with { Weniger = h?.Kriterium ?? auftrag.Weniger, Dauer = TimeSpan.FromTicks(Interlocked.Read(ref dauer)) };
            return new(Art, jetzt, optimierer.BesterStand().Spiele, uhr.Elapsed, fertig, h?.Schritte() ?? string.Empty, h?.Erreicht)
            {
                Kette = kette?.Schritte() ?? [],
                KetteErreicht = kette?.Erreicht() ?? new Dictionary<Kostenkriterium, int>(),
                Ausgleich = ausgleich?.Stand(),
            };
        }

        /// <summary>
        /// Bei einem Kriterium Schritt für Schritt weniger versuchen; was frühere Versuche erreicht haben, bleibt als weiche Grenze.
        /// Beim Ausgleich zählt das Kriterium stattdessen mehr (der Ausgleich drückt es dann zuerst).
        /// </summary>
        /// <param name="k">Das Kriterium.</param>
        /// <param name="mehr">So viel länger rechnet der Lauf.</param>
        public void Verringern(Kostenkriterium k, TimeSpan mehr)
        {
            lock (teilneuplanerSperre)
            {
                long bis = Math.Max(Interlocked.Read(ref dauer), uhr.Elapsed.Ticks);
                if (ausgleich is { } a)
                {
                    a.Bevorzugen(k);
                    Interlocked.Exchange(ref dauer, bis + mehr.Ticks);
                    return;
                }

                if (herausforderung is { Erreicht: int e } bisher)
                {
                    verringert[bisher.Kriterium] = e;
                }

                var weitere = new Dictionary<Kostenkriterium, int>(auftrag.WeicheGrenzen ?? new Dictionary<Kostenkriterium, int>());
                foreach ((Kostenkriterium j, int g) in verringert.Where(x => x.Key != k))
                {
                    weitere[j] = g;
                }

                herausforderung = new Herausforderung(laufStaffel, laufOptionen, k, laufZeiten.Schritt, laufZeiten.Schrittzeit, TimeSpan.Zero, weitere);
                Interlocked.Exchange(ref dauer, bis + mehr.Ticks);
            }
        }

        /// <summary>Rechnet länger (ab jetzt, wenn der Lauf schon länger rechnet als geplant).</summary>
        /// <param name="mehr">So viel länger.</param>
        public void Verlaengern(TimeSpan mehr)
        {
            long bis = Math.Max(Interlocked.Read(ref dauer), uhr.Elapsed.Ticks);
            Interlocked.Exchange(ref dauer, bis + mehr.Ticks);
        }

        public void Warten(Func<bool> abbruch)
        {
            while (!faden.Join(TimeSpan.FromMilliseconds(500)))
            {
                if (abbruch())
                {
                    Beenden();
                }
            }
        }

        public void Beenden()
        {
            ende.Cancel();
            faden.Join(TimeSpan.FromSeconds(10));
        }

        public void Dispose()
        {
            Beenden();
            lock (teilneuplanerSperre)
            {
                teilneuplaner?.Dispose();
                teilneuplaner = null;
            }

            optimierer.Dispose();
            ende.Dispose();
        }

        /// <summary>Neben der Abkühlsuche rechnen die Inseln nur mit wenigen Kernen (Peter, 24.12.2026: Sie findet viel bessere Pläne).</summary>
        private int Inselkerne() => mitAbkuehlen ? Math.Max(1, laufKerne / 8) : laufKerne;

        /// <summary>So viele Fäden der Abkühlsuche rechnen: nach dem Beweis mehr, weil der Löser sie dann nicht mehr braucht.</summary>
        private int Kettenkerne() => bewiesen ? Math.Max(laufKerne, KerneNachBeweis) : laufKerne;

        /// <summary>Startet die Abkühlsuche mit der jetzigen Einteilung; ihre Pläne gelten wie die des Lösers (Aufruf mit Sperre).</summary>
        private void AbkuehlenStarten()
        {
            if (!mitAbkuehlen)
            {
                return;
            }

            abkuehlsuche?.Dispose();
            optimierer.Kerngrenze = Inselkerne();
            abkuehlsuche = new Abkuehlsuche(
                laufStaffel,
                laufOptionen,
                abkuehleinteilung,
                auftrag.WeicheGrenzen?.Keys ?? [],
                Math.Max(laufKerne, KerneNachBeweis),
                plan =>
                {
                    Interlocked.Exchange(ref abgekuehlt, uhr.Elapsed.Ticks);
                    optimierer.PlanEinspielen(plan, Inseloptimierer.Abkuehlen);
                },
                Loesergruppen.Zuerst(auftrag.Grenzen),
                anfang: auftrag.Start is { Count: > 0 } von ? [von] : null)
            {
                Pausiert = optimierer.Pausiert,
                Aktiv = Kettenkerne(),
            };
        }

        /// <summary>Gibt der Abkühlsuche den besten Plan des Laufs, z. B. vom Löser.</summary>
        private void BestenWeitergeben()
        {
            lock (teilneuplanerSperre)
            {
                if (abkuehlsuche is not null && optimierer.BesterStand().Spiele is { Count: > 0 } plan)
                {
                    abkuehlsuche.Einspielen(plan);
                }
            }
        }

        private void Rechnen()
        {
            try
            {
                optimierer.Starten();
                lock (teilneuplanerSperre)
                {
                    teilneuplaner?.Starten();
                    AbkuehlenStarten();
                    gestartet = true;
                }

                uhr.Start();
                while (!ende.IsCancellationRequested && uhr.Elapsed.Ticks < Interlocked.Read(ref dauer) && optimierer.Fehler is null)
                {
                    ende.Token.WaitHandle.WaitOne(200);

                    // Wie im Automodus des Expertenmodus: Je laufende Rechnung von HiGHS ruht eine Insel.
                    optimierer.Ruhend = Highsauslastung.Laufend;
                    Herausforderung? h = herausforderung;
                    h?.Pruefen(optimierer, uhr.Elapsed);
                    kette?.Pruefen(optimierer, uhr.Elapsed);
                    ausgleich?.Pruefen(optimierer, uhr.Elapsed);
                    BestenWeitergeben();
                    if ((endetMitGrenze && h is { Fertig: true }) || (ausgleich is { Fertig: true } && uhr.Elapsed >= ausgleichEndetAb))
                    {
                        break;
                    }
                }
            }
            finally
            {
                uhr.Stop();
                lock (teilneuplanerSperre)
                {
                    teilneuplaner?.Dispose();
                    teilneuplaner = null;
                    abkuehlsuche?.Dispose();
                    abkuehlsuche = null;
                }

                optimierer.Stoppen();
                fertig = true;
            }
        }
    }
}
