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
/// <item>Grundpläne: Abkühlsuche und Inselmodell (das Verfahren des AndiGenerators) finden abwechselnd verschiedene Anfänge, CP-SAT
/// bringt jeden davon auf bestmögliche Pflicht, Wünsche und Vorgaben.</item>
/// <item>Weitersuchen: Jeder Faden kühlt von einem dieser Pläne aus ab oder kreuzt vorher zwei (genetisches Verfahren). Pläne, die sich
/// ähneln, bilden ein Tal; von jedem Tal bleibt der beste, damit nicht alle im selben landen.</item>
/// <item>Daneben verbessert CP-SAT reihum die besten Täler.</item>
/// </list>
/// </summary>
public sealed class Talsuche : IDisposable
{
    /// <summary>So viele Züge macht eine Kette, bevor sie auf Uhr und Temperatur sieht.</summary>
    private const int Block = 2000;

    /// <summary>So viele Pläne bewertet eine Kette (wie in der <see cref="Abkuehlsuche"/>).</summary>
    private const long JeKette = 6_000_000;

    /// <summary>Temperatur am Ende einer Kette.</summary>
    private const double Kalt = 2.5;

    private static readonly TimeSpan KetteHoechstens = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan AnfangSuchen = TimeSpan.FromSeconds(12);

    private readonly Staffel staffel;
    private readonly Berechnungsoptionen optionen;
    private readonly Talauftrag auftrag;
    private readonly Abkuehlgewichte gewichte;
    private readonly RefPlan vorlage;
    private readonly KernDefinition definition;
    private readonly Loesung leer;
    private readonly List<Tal> taeler = [];
    private readonly Lock sperre = new();
    private readonly Stopwatch uhr = Stopwatch.StartNew();
    private readonly Thread[] faeden;
    private readonly int grundfaeden;
    private int naechsterAnfang;
    private int grundplaene;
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
        vorlage = RefPlan.Laden(this.staffel, optionen);
        definition = new KernDefinition(vorlage);
        leer = NeueKette().Bester.Kopie();

        // Je vier Kerne ein Grundplan zur selben Zeit; CP-SAT nutzt erst mit mehreren Fäden seine verschiedenen Verfahren.
        int kerne = Math.Max(1, auftrag.Kerne);
        int gleichzeitig = Math.Clamp(kerne / 4, 1, Math.Max(1, auftrag.Taeler));
        grundfaeden = Math.Max(2, kerne / gleichzeitig);
        var grund = new CountdownEvent(gleichzeitig);
        faeden =
        [
            .. Enumerable.Range(0, gleichzeitig).Select(_ => Faden("Grundpläne", () =>
            {
                try
                {
                    GrundplaeneSuchen();
                }
                finally
                {
                    grund.Signal();
                }
            })),
            .. Enumerable.Range(0, kerne).Select(_ => Faden("Weitersuchen", () =>
            {
                grund.Wait();
                Weitersuchen();
            })),
            Faden("Löser", () =>
            {
                grund.Wait();
                LoeserVerbessern(Math.Clamp(kerne / 4, 2, 8));
            }),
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

    /// <summary>Holt den Stand: die Täler, das beste zuerst.</summary>
    /// <returns>Der Stand.</returns>
    public Talstand Stand()
    {
        lock (sperre)
        {
            Loesung? bester = taeler.Count == 0 ? null : taeler[0].Plan;
            return new Talstand(
                uhr.Elapsed,
                Volatile.Read(ref grundplaene),
                [.. taeler.Select(t => new Talplan(t.Nummer, t.Herkunft, Spiele(t.Plan), Verschieden(bester!, t.Plan), t.Seit))],
                ketten,
                (kreuzungen, kreuzungenBesser),
                (loeserlaeufe, loeserBesser));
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

    private bool GrundZuEnde() => beendet || uhr.Elapsed >= auftrag.Grundzeit;

    /// <summary>Verschiedene Anfänge suchen und jeden mit CP-SAT auf bestmögliche Pflicht, Wünsche und Vorgaben bringen.</summary>
    private void GrundplaeneSuchen()
    {
        while (!GrundZuEnde() && Interlocked.Increment(ref naechsterAnfang) is int i && i <= auftrag.Taeler)
        {
            bool inseln = i % 2 == 0;
            IReadOnlyList<Spiel> anfang = inseln ? MitInseln() : MitAbkuehlen();
            if (beendet)
            {
                return;
            }

            IReadOnlyList<Spiel> plan = Loesen(anfang, grundfaeden, [[.. auftrag.Vorgaben]], GrundZuEnde);
            string herkunft = inseln ? "Inseln" : "Abkühlen";
            Aufnehmen(plan.Count > 0 ? plan : anfang, plan.Count > 0 ? herkunft + " + CP-SAT" : herkunft);
            Interlocked.Increment(ref grundplaene);
        }
    }

    private IReadOnlyList<Spiel> MitAbkuehlen()
    {
        IReadOnlyList<Spiel> bester = [];
        using (var suche = new Abkuehlsuche(staffel, optionen, auftrag.Einteilung, auftrag.Vorgaben, grundfaeden, p => Volatile.Write(ref bester, p), auftrag.Zuerst))
        {
            Warten(AnfangSuchen);
        }

        return bester;
    }

    private IReadOnlyList<Spiel> MitInseln()
    {
        using var suche = new Inseloptimierer(staffel, optionen, Optimierungseinstellungen.Standard with { Automodus = true, AutoStufen = auftrag.Einteilung, Kerne = grundfaeden });
        suche.Starten();
        Warten(AnfangSuchen);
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

    /// <summary>Pflicht und Wünsche mit CP-SAT ab einem Plan bestmöglich, danach die Gruppen; leer ohne Plan.</summary>
    private IReadOnlyList<Spiel> Loesen(IReadOnlyList<Spiel> anfang, int kerne, IReadOnlyList<IReadOnlyList<Kostenkriterium>> danach, Func<bool> aufhoeren)
    {
        IReadOnlyList<Spiel> letzter = [];
        Schrankenbericht bericht = Ligaschranke.Berechnen(
            staffel,
            optionen,
            auftrag.Loeser(kerne),
            Ligaschranke.StandardZeitJeStufe,
            auftrag.Einteilung,
            f => letzter = f.Plan is { Count: > 0 } p ? p : letzter,
            aufhoeren: aufhoeren,
            startplan: () => anfang,
            laufzeit: auftrag.Laufzeit,
            mitVarianten: false,
            mitStufeC: false,
            danach: danach,
            zuerst: auftrag.Zuerst);
        return bericht.Plan.Count > 0 ? bericht.Plan : letzter;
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

    /// <summary>CP-SAT senkt reihum bei den besten Tälern Wünsche, Vorgaben und Feinschliff.</summary>
    private void LoeserVerbessern(int kerne)
    {
        IReadOnlyList<Kostenkriterium> feinschliff = [Kostenkriterium.WechselFenster, Kostenkriterium.WechselSerie, Kostenkriterium.Spielverteilung, Kostenkriterium.AbstandHeimAuswaerts];
        while (!beendet && auftrag.LoeserHilft)
        {
            Tal? tal;
            lock (sperre)
            {
                tal = taeler.Select((t, i) => (Tal: t, Rang: i + (2 * t.Loeserlaeufe))).OrderBy(x => x.Rang).FirstOrDefault().Tal;
                if (tal is not null)
                {
                    tal.Loeserlaeufe++;
                }
            }

            if (tal is null)
            {
                Thread.Sleep(500);
                continue;
            }

            TimeSpan bis = uhr.Elapsed + TimeSpan.FromSeconds(90);
            IReadOnlyList<Spiel> plan = Loesen(Spiele(tal.Plan), kerne, [[.. auftrag.Vorgaben], feinschliff], () => beendet || uhr.Elapsed >= bis);
            Interlocked.Increment(ref loeserlaeufe);
            if (plan.Count > 0 && Aufnehmen(plan, $"Tal {tal.Nummer} + CP-SAT"))
            {
                Interlocked.Increment(ref loeserBesser);
            }
        }
    }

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
    /// Nimmt einen Plan auf: Er ersetzt das Tal, dem er ähnelt (mindestens drei von vier Spielen gleich), wenn er besser ist; sonst
    /// ist er ein neues Tal, und das schlechteste fällt weg.
    /// </summary>
    /// <returns><c>true</c>, wenn er aufgenommen wurde.</returns>
    private bool Aufnehmen(Loesung plan, long wert, string herkunft)
    {
        lock (sperre)
        {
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
