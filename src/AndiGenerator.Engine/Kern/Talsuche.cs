// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Engine.Kern;

/// <summary>
/// Versuch (Peter, 27.12.2026: „verschiedene Algorithmen verbinden“, „mehrere Grundpläne finden, die man dann nachoptimiert und
/// kombiniert“), bisher nur für <c>andigen taeler</c>: Statt von einem Plan mit bestmöglichen Wünschen aus sucht sie von vielen.
/// <list type="number">
/// <item>Grundplan: CP-SAT bringt Pflicht, Wünsche und Vorgaben einmal so weit herunter wie möglich, ausgehend von der Abkühlsuche.</item>
/// <item>Täler: Bei diesen Werten sucht CP-SAT Pläne, die sich in möglichst vielen Spielen unterscheiden, oder bringt Pläne des
/// Inselmodells (das Verfahren des AndiGenerators) und der Abkühlsuche mit so wenigen Änderungen wie möglich dorthin.</item>
/// <item>Weitersuchen: Jeder Faden kühlt vom ersten guten Plan an von einem Tal aus ab oder kreuzt vorher zwei (genetisches Verfahren).
/// Pläne, die sich ähneln, bilden ein Tal; von jedem bleibt der beste. Wer Pflicht oder Wünsche schlechter erfüllt, ist keins.</item>
/// <item>Daneben verbessert CP-SAT reihum den Feinschliff der Täler und kreuzt sie, wenn es stockt.</item>
/// </list>
/// </summary>
public sealed class Talsuche : IDisposable
{
    /// <summary>So viele Züge macht eine Kette, bevor sie auf Uhr und Temperatur sieht.</summary>
    private const int Block = 2000;

    /// <summary>
    /// So viele Pläne bewertet eine Kette, etwa eine Sekunde: kurz, dafür viele Kreuzungen (Peter, 27.12.2026: „auch kurze Optimierungen
    /// nutzen, quasi als Teil der Suche“). Gemessen in der 4. Kreisklasse (RTTVR), Punkte im Feinschliff nach 2,5 Minuten: 6 Mio. 376,
    /// 1,5 Mio. 386, 400.000 361, 100.000 397.
    /// </summary>
    private const long JeKette = 400_000;

    /// <summary>Temperatur am Ende einer Kette.</summary>
    private const double Kalt = 2.5;

    /// <summary>Ein neues Tal soll sich von jedem bekannten in so vielen Spielen unterscheiden.</summary>
    private const double Anders = 0.6;

    /// <summary>So viele Vorgaben mehr als der beste Plan darf ein Tal verletzen.</summary>
    private const long VorgabenMehr = 3;

    private static readonly TimeSpan KetteHoechstens = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan InselnSuchen = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan TalSuchen = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan TalVerbessern = TimeSpan.FromSeconds(40);

    private static readonly Kostenkriterium[] Feinschliff = [Kostenkriterium.WechselFenster, Kostenkriterium.WechselSerie, Kostenkriterium.Spielverteilung, Kostenkriterium.AbstandHeimAuswaerts];

    private readonly Staffel staffel;
    private readonly Berechnungsoptionen optionen;
    private readonly Talauftrag auftrag;
    private readonly Abkuehlgewichte gewichte;
    private readonly IReadOnlyCollection<Kostenkriterium> feinschliff;
    private readonly RefPlan vorlage;
    private readonly KernDefinition definition;
    private readonly Loesung leer;
    private readonly List<Tal> taeler = [];
    private readonly Lock sperre = new();
    private readonly Stopwatch uhr = Stopwatch.StartNew();
    private readonly Thread[] faeden;
    private readonly ManualResetEventSlim grundFertig = new();
    private IReadOnlyList<Spiel>? verworfen;
    private int neueTaeler;
    private int nummer;
    private int kreuzungen;
    private int kreuzungenBesser;
    private int ketten;
    private int loeserlaeufe;
    private int loeserBesser;
    private volatile bool beendet;
    private Exception? fehler;

    /// <summary>Beginnt die Suche.</summary>
    /// <param name="staffel">Die Staffel; ihr bestehender Plan zählt nicht.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="auftrag">Was gerechnet wird.</param>
    public Talsuche(Staffel staffel, Berechnungsoptionen optionen, Talauftrag auftrag)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(auftrag);
        this.staffel = staffel with { BestehenderSpielplan = [] };
        this.optionen = optionen;
        this.auftrag = auftrag;
        gewichte = new Abkuehlgewichte(auftrag.Einteilung.Vervollstaendigt(), [.. auftrag.Vorgaben], optionen, auftrag.Zuerst);
        feinschliff = auftrag.Einteilung.WieMeinl ? [.. Enum.GetValues<Kostenkriterium>().Where(k => Meinlwertung.Preis(k, auftrag.Einteilung.Meinl) > 0)] : Feinschliff;
        vorlage = RefPlan.Laden(this.staffel, optionen);
        definition = new KernDefinition(vorlage);
        leer = NeueKette().Bester.Kopie();

        // Die Hälfte der Kerne gehört nach dem Grundplan CP-SAT, die andere der Abkühlsuche; davor hat CP-SAT drei Viertel.
        int kerne = Math.Max(1, auftrag.Kerne);
        int loeser = auftrag.LoeserHilft ? Math.Max(1, kerne / 6) : 0;
        int jeLoeser = Math.Max(2, kerne / 2 / Math.Max(1, loeser));
        int abkuehlen = Math.Max(1, auftrag.LoeserHilft ? kerne - (loeser * jeLoeser) : kerne);
        faeden =
        [
            Faden("Grundplan", () =>
            {
                try
                {
                    GrundplanSuchen(Math.Max(2, kerne * 3 / 4));
                }
                finally
                {
                    grundFertig.Set();
                }
            }),
            .. Enumerable.Range(0, abkuehlen).Select(i => Faden("Abkühlen", () =>
            {
                if (i >= Math.Max(1, kerne / 4))
                {
                    grundFertig.Wait();
                }

                Weitersuchen();
            })),
            .. Enumerable.Range(0, loeser).Select(i => Faden("Löser", () =>
            {
                grundFertig.Wait();
                TaelerSuchen(i, jeLoeser);
            })),
        ];
        foreach (Thread f in faeden)
        {
            f.Start();
        }
    }

    /// <summary>Holt den Fehler, mit dem ein Faden endete, oder <c>null</c>.</summary>
    public Exception? Fehler => Volatile.Read(ref fehler);

    /// <summary>Holt die vergangene Zeit.</summary>
    public TimeSpan Zeit => uhr.Elapsed;

    /// <summary>Was der Feinschliff eines Plans in dieser Suche kostet, mit gleichmäßiger Verteilung; kleiner ist besser.</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="einteilung">Die Einteilung der Kriterien.</param>
    /// <param name="vorgaben">Die Vorgaben (sie zählen hier nicht).</param>
    /// <param name="plan">Der Plan.</param>
    /// <returns>Die Punkte.</returns>
    public static long Feinpunkte(Staffel staffel, Berechnungsoptionen optionen, Stufeneinteilung einteilung, IReadOnlyCollection<Kostenkriterium> vorgaben, IReadOnlyList<Spiel> plan)
    {
        ArgumentNullException.ThrowIfNull(einteilung);
        var gewichte = new Abkuehlgewichte(einteilung.Vervollstaendigt(), vorgaben, optionen);
        return new Abkuehlkette(new KernPlan(RefPlan.Laden(staffel with { BestehenderSpielplan = plan }, optionen)), gewichte, 0).BesterWert % 1_000_000;
    }

    /// <summary>Holt den Stand: die Täler, das beste zuerst.</summary>
    /// <returns>Der Stand.</returns>
    public Talstand Stand()
    {
        lock (sperre)
        {
            Loesung? bester = taeler.Count == 0 ? null : taeler[0].Plan;
            return new Talstand(
                uhr.Elapsed,
                grundFertig.IsSet,
                [.. taeler.Select(t => new Talplan(t.Nummer, t.Herkunft, Spiele(t.Plan), Verschieden(bester!, t.Plan), t.Seit))],
                ketten,
                (kreuzungen, kreuzungenBesser),
                (loeserlaeufe, loeserBesser),
                neueTaeler);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        beendet = true;
        foreach (Thread f in faeden)
        {
            f.Join();
        }

        grundFertig.Dispose();
    }

    /// <summary>So viele Spiele liegen in den beiden Plänen auf verschiedenen Terminen.</summary>
    private static int Verschieden(Loesung a, Loesung b)
    {
        int anzahl = 0;
        for (int s = 0; s < a.Wunsch.Length; s++)
        {
            // Jede Ansetzung zählt einmal: am Termin des ersten Plans.
            anzahl += a.Wunsch[s] >= 0 && a.Wunsch[s] != b.Wunsch[s] ? 1 : 0;
        }

        return anzahl;
    }

    /// <summary>Der Teil eines Rangwerts vor den Vorgaben: fehlende Spiele, Pflicht und Wünsche.</summary>
    private static long Wuensche(long wert) => Abkuehlkette.Vorrang(wert) / 1000;

    private Thread Faden(string name, Action rechnen) => new(() =>
    {
        try
        {
            rechnen();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Der Faden endet; der Aufrufer sieht den Fehler und beendet die Suche.
            Interlocked.CompareExchange(ref fehler, ex, null);
            beendet = true;
        }
    }) { IsBackground = true, Name = name, Priority = ThreadPriority.BelowNormal };

    private Abkuehlkette NeueKette(IReadOnlyList<Spiel>? plan = null) => plan is null
        ? new Abkuehlkette(new KernPlan(vorlage, definition), gewichte, Random.Shared.Next())
        : new Abkuehlkette(new KernPlan(RefPlan.Laden(staffel with { BestehenderSpielplan = plan }, optionen)), gewichte, 0);

    /// <summary>Pflicht, Wünsche und Vorgaben mit CP-SAT so weit wie möglich; bessere Pläne unterwegs sind gleich Täler.</summary>
    private void GrundplanSuchen(int kerne)
    {
        bool ZuEnde() => beendet || uhr.Elapsed >= auftrag.Grundzeit;
        Schrankenbericht bericht = Ligaschranke.Berechnen(
            staffel,
            optionen,
            auftrag.Loeser(kerne),
            Ligaschranke.StandardZeitJeStufe,
            auftrag.Einteilung,
            f => Aufnehmen(f.Plan ?? [], "CP-SAT"),
            aufhoeren: ZuEnde,
            startplan: Bester,
            laufzeit: auftrag.Laufzeit,
            mitVarianten: false,
            mitStufeC: false,
            danach: [[.. auftrag.Vorgaben]],
            zuerst: auftrag.Zuerst);
        Aufnehmen(bericht.Plan, "CP-SAT");
    }

    private IReadOnlyList<Spiel>? Bester()
    {
        lock (sperre)
        {
            return taeler.Count == 0 ? null : Spiele(taeler[0].Plan);
        }
    }

    private IReadOnlyList<Spiel> MitInseln(int kerne)
    {
        using var suche = new Inseloptimierer(staffel, optionen, Optimierungseinstellungen.Standard with { Automodus = true, AutoStufen = auftrag.Einteilung, Kerne = kerne });
        suche.Starten();
        Warten(InselnSuchen);
        suche.Stoppen();
        return suche.BesterStand().Spiele;
    }

    private void Warten(TimeSpan dauer)
    {
        TimeSpan bis = uhr.Elapsed + dauer;
        while (!beendet && uhr.Elapsed < bis)
        {
            Thread.Sleep(100);
        }
    }

    /// <summary>Kühlt von den Tälern aus ab, jedes zweite Mal von einer Kreuzung zweier Täler.</summary>
    private void Weitersuchen()
    {
        Abkuehlkette kette = NeueKette();
        var zufall = new Random();
        while (!beendet)
        {
            Tal? von;
            Tal? mit = null;
            lock (sperre)
            {
                von = Waehlen(zufall, null);
                if (von is not null && auftrag.Kreuzen && taeler.Count > 1 && zufall.Next(2) == 0)
                {
                    mit = Waehlen(zufall, von);
                }

                if (von is not null)
                {
                    von.Versuche++;
                }
            }

            // Mal darf die Kette unterwegs leichter gegen die Wünsche verstoßen (so kommt sie aus dem Tal), mal nicht.
            kette.Strenge(zufall.Next(2) == 0 ? 1 : 5);
            Loesung anfang = von?.Plan ?? leer;
            kette.Uebernehmen(mit is null ? anfang : Kreuzen(anfang, mit.Plan, zufall));
            kette.BestenVergessen();
            if (!Abkuehlen(kette, von is null ? 7 : 3 + (zufall.NextDouble() * 2)))
            {
                return;
            }

            bool besser = Aufnehmen(kette.Bester, kette.BesterWert, mit is null ? $"Tal {von?.Nummer} abgekühlt" : $"Kreuzung {von!.Nummer} × {mit.Nummer}");
            Interlocked.Increment(ref ketten);
            if (mit is not null)
            {
                Interlocked.Increment(ref kreuzungen);
                Interlocked.Add(ref kreuzungenBesser, besser ? 1 : 0);
            }
        }
    }

    /// <summary>Das Tal mit gutem Rang und wenigen Versuchen (Aufruf mit Sperre).</summary>
    private Tal? Waehlen(Random zufall, Tal? ausser) => taeler
        .Where(t => t != ausser)
        .Select((t, i) => (Tal: t, Rang: i + (0.5 * t.Versuche) + (2 * zufall.NextDouble())))
        .OrderBy(x => x.Rang)
        .FirstOrDefault().Tal;

    /// <summary>
    /// Kreuzt zwei Pläne: Alle Spiele einiger Mannschaften kommen (Hin- und Rückspiel zusammen) aus dem zweiten; was dort mit einem Spiel
    /// des ersten am selben Tag zusammenstößt, bleibt offen und wird beim Abkühlen neu angesetzt.
    /// </summary>
    private Loesung Kreuzen(Loesung a, Loesung b, Random zufall)
    {
        Loesung kind = a.Kopie();
        int[] mannschaften = [.. Enumerable.Range(0, definition.N)];
        zufall.Shuffle(mannschaften);
        var ausB = new HashSet<int>(mannschaften.Take(zufall.Next(1, Math.Max(2, (definition.N / 2) + 1))));
        var tage = new HashSet<(int Mannschaft, int Tag)>();

        // Bei wenigen Mannschaften alle ihre Spiele, bei vielen die untereinander.
        bool AusB(int s) => ausB.Count <= 2
            ? ausB.Contains(definition.SpielHeim[s]) || ausB.Contains(definition.SpielGast[s])
            : ausB.Contains(definition.SpielHeim[s]) && ausB.Contains(definition.SpielGast[s]);

        foreach (int s in Enumerable.Range(0, kind.Wunsch.Length).OrderByDescending(AusB))
        {
            if (AusB(s))
            {
                kind.Datum[s] = b.Datum[s];
                kind.Optionen[s] = b.Optionen[s];
                kind.MaxHeim[s] = b.MaxHeim[s];
                kind.Wunsch[s] = b.Wunsch[s];
                kind.NichtNotwendig[s] = b.NichtNotwendig[s];
            }

            if (kind.Datum[s] == 0.0)
            {
                continue;
            }

            int tag = (int)Math.Floor(kind.Datum[s]);
            if (tage.Contains((definition.SpielHeim[s], tag)) || tage.Contains((definition.SpielGast[s], tag)))
            {
                kind.Datum[s] = 0.0;
                kind.Wunsch[s] = -1;
                continue;
            }

            tage.Add((definition.SpielHeim[s], tag));
            tage.Add((definition.SpielGast[s], tag));
        }

        return kind;
    }

    private bool Abkuehlen(Abkuehlkette kette, double heiss)
    {
        var dauer = Stopwatch.StartNew();
        long vorher = kette.Plaene;
        double anteil = 0;
        while (anteil < 1)
        {
            if (beendet)
            {
                return false;
            }

            kette.Rechnen(heiss * Math.Pow(Kalt / heiss, anteil), Block);
            anteil = Math.Max((double)(kette.Plaene - vorher) / JeKette, dauer.Elapsed / KetteHoechstens);
        }

        return true;
    }

    /// <summary>Sucht mit CP-SAT neue Täler, solange welche fehlen (danach jedes vierte Mal), und verbessert sonst reihum die besten.</summary>
    private void TaelerSuchen(int faden, int kerne)
    {
        ISchrankenloeser loeser = auftrag.Loeser(kerne);
        Ligaschranke.Talmodell? modell = null;
        long gehalten = long.MaxValue;
        int runde = -1;
        while (!beendet)
        {
            runde++;
            Tal[] stand;
            lock (sperre)
            {
                stand = [.. taeler];
            }

            // Ein Plan mit besserer Pflicht, Wünschen oder Vorgaben: ab jetzt gelten seine Werte.
            if (stand.Length > 0 && (modell is null || Abkuehlkette.Vorrang(stand[0].Wert) < gehalten))
            {
                gehalten = Abkuehlkette.Vorrang(stand[0].Wert);
                modell = Ligaschranke.Talmodell.Bauen(staffel, optionen, loeser, auftrag.Einteilung, (auftrag.Vorgaben, feinschliff), Spiele(stand[0].Plan), () => beendet);
            }

            if (stand.Length == 0 || modell is null)
            {
                // Ohne Plan, oder das Modell kennt die Staffel nicht (dann bleibt es bei der Abkühlsuche).
                Warten(TimeSpan.FromSeconds(2));
                continue;
            }

            if ((stand.Length < auftrag.Taeler && runde % 3 != 2) || runde % 4 == 3)
            {
                NeuesTal(modell, stand, runde + faden, kerne);
            }
            else
            {
                Verbessern(modell);
            }
        }
    }

    /// <summary>Ein neues Tal: weit weg von den bekannten, aus dem Inselmodell oder aus einem verworfenen Plan der Abkühlsuche.</summary>
    private void NeuesTal(Ligaschranke.Talmodell modell, Tal[] stand, int art, int kerne)
    {
        IReadOnlyList<Spiel>? plan = null;
        string herkunft = "CP-SAT, weit weg";
        if (art % 3 == 1)
        {
            herkunft = "Inseln + CP-SAT";
            plan = modell.Reparieren(MitInseln(kerne));
        }
        else if (art % 3 == 2 && Interlocked.Exchange(ref verworfen, null) is { } alter)
        {
            herkunft = "Abkühlen + CP-SAT";
            plan = modell.Reparieren(alter);
        }

        if (plan is null && !beendet)
        {
            herkunft = "CP-SAT, weit weg";
            plan = modell.Anderer(Spiele(stand[Random.Shared.Next(stand.Length)].Plan), [.. stand.Select(t => (IReadOnlyList<Spiel>)Spiele(t.Plan))], Anders, TalSuchen);
        }

        if (plan is null || beendet)
        {
            return;
        }

        // Ist noch Platz, kann die Abkühlsuche gleich dort beginnen; sonst muss es erst mit den besten mithalten.
        bool neu = Aufnehmen(plan, herkunft);
        if (modell.Verbessern(plan, () => null, TalVerbessern) is { } besser)
        {
            neu |= Aufnehmen(besser, herkunft);
        }

        Interlocked.Add(ref neueTaeler, neu ? 1 : 0);
    }

    private void Verbessern(Ligaschranke.Talmodell modell)
    {
        Tal tal;
        lock (sperre)
        {
            tal = taeler.Select((t, i) => (Tal: t, Rang: i + (2 * t.Loeserlaeufe))).OrderBy(x => x.Rang).First().Tal;
            tal.Loeserlaeufe++;
        }

        IReadOnlyList<Spiel>? Partner()
        {
            lock (sperre)
            {
                return taeler.Where(t => t != tal).OrderBy(_ => Random.Shared.Next()).Select(t => Spiele(t.Plan)).FirstOrDefault();
            }
        }

        Interlocked.Increment(ref loeserlaeufe);
        if (modell.Verbessern(Spiele(tal.Plan), Partner, TalVerbessern) is { } plan && Aufnehmen(plan, $"Tal {tal.Nummer} + CP-SAT"))
        {
            Interlocked.Increment(ref loeserBesser);
        }
    }

    /// <summary>Ob ein Plan Pflicht oder Wünsche schlechter erfüllt als der beste oder zu viele Vorgaben mehr verletzt (Aufruf mit Sperre).</summary>
    private bool ZuSchlecht(long wert) => Wuensche(wert) > Wuensche(taeler[0].Wert) || Abkuehlkette.Vorrang(wert) > Abkuehlkette.Vorrang(taeler[0].Wert) + VorgabenMehr;

    private bool Aufnehmen(IReadOnlyList<Spiel> plan, string herkunft)
    {
        if (plan.Count == 0)
        {
            return false;
        }

        Abkuehlkette kette = NeueKette(plan);
        return Aufnehmen(kette.Bester, kette.BesterWert, herkunft);
    }

    /// <summary>
    /// Nimmt einen Plan auf, der Pflicht und Wünsche so gut erfüllt wie der beste: Er ersetzt das Tal, dem er ähnelt (mindestens drei von vier Spielen gleich), wenn er besser ist; sonst
    /// ist er ein neues Tal, und das schlechteste fällt weg.
    /// </summary>
    /// <returns><c>true</c>, wenn er aufgenommen wurde.</returns>
    private bool Aufnehmen(Loesung plan, long wert, string herkunft)
    {
        lock (sperre)
        {
            if (taeler.Count > 0 && ZuSchlecht(wert))
            {
                // Für CP-SAT ein Anfang: ähnlich, aber mit den Werten der besten.
                verworfen = Spiele(plan);
                return false;
            }

            int spiele = plan.Wunsch.Count(w => w >= 0);
            List<Tal> aehnlich = [.. taeler.Where(t => Verschieden(t.Plan, plan) <= spiele / 4)];
            if (aehnlich.Exists(t => t.Wert <= wert) || (aehnlich.Count == 0 && taeler.Count >= auftrag.Taeler && taeler[^1].Wert <= wert))
            {
                return false;
            }

            int nr = aehnlich.Count > 0 ? aehnlich[0].Nummer : ++nummer;
            taeler.RemoveAll(aehnlich.Contains);
            taeler.Add(new Tal(nr, plan.Kopie(), wert, herkunft, uhr.Elapsed));
            taeler.Sort((a, b) => a.Wert.CompareTo(b.Wert));
            taeler.RemoveAll(t => ZuSchlecht(t.Wert));
            if (taeler.Count > auftrag.Taeler)
            {
                taeler.RemoveAt(taeler.Count - 1);
            }

            return true;
        }
    }

    private List<Spiel> Spiele(Loesung l) => [.. l.Datum.Select((datum, s) => new Spiel(
        datum != 0.0 ? DelphiDatum.ZuDateTime(datum) : null,
        definition.Name[definition.SpielHeim[s]],
        definition.Name[definition.SpielGast[s]],
        string.Empty))];

    private sealed class Tal(int nummer, Loesung plan, long wert, string herkunft, TimeSpan seit)
    {
        public int Nummer { get; } = nummer;

        public Loesung Plan { get; } = plan;

        public long Wert { get; } = wert;

        public string Herkunft { get; } = herkunft;

        public TimeSpan Seit { get; } = seit;

        public int Versuche { get; set; }

        public int Loeserlaeufe { get; set; }
    }
}
