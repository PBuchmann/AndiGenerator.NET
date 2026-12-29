// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Kern;

/// <summary>
/// Viele Pläne kühlen gleichzeitig ab (Peter, 23.12.2026: „mehrere Startpunkte“, „ich will den besten Plan in einem Durchlauf“): Auf jedem
/// Faden eine <see cref="Abkuehlkette"/> nach der anderen, von einem leeren Plan oder von einem der besten aus
/// (<see cref="Abkuehlvorrat"/>). Pflicht und Wünsche löst CP-SAT in schweren Klassen besser; von seinen Plänen aus senkt diese Suche den
/// Rest. Die Fäden rechnen mit niedriger Priorität.
/// </summary>
public sealed class Abkuehlsuche : IDisposable
{
    /// <summary>So viele Züge macht eine Kette, bevor sie auf Uhr und Temperatur sieht.</summary>
    private const int Block = 2000;

    /// <summary>
    /// So viele Pläne bewertet eine Kette, etwa 15 Sekunden. Gemessen an der Kreisliga B: kürzere enden schlechter, längere sind bei gleicher
    /// Rechenzeit nicht besser als mehrere.
    /// </summary>
    private const long JeKette = 6_000_000;

    /// <summary>Temperatur am Ende einer Kette, in Tagen zu langer Pause; darunter wird kaum noch etwas besser.</summary>
    private const double Kalt = 2.5;

    /// <summary>Was ein Verstoß gegen die Pflicht in den Rangpunkten wiegt; ein Verstoß im Feinschliff wiegt 1 bis 6.</summary>
    private const int PunktePflicht = 600;

    /// <summary>Dasselbe für einen Wunsch.</summary>
    private const int PunkteWunsch = 120;

    /// <summary>Dasselbe für die wichtigste Vorgabe (Güte).</summary>
    private const int PunkteVorgabe = 60;

    /// <summary>
    /// So viel wiegt eine Vorgabe mindestens: etwas mehr als jeder Verstoß im Feinschliff. Sonst gilt das Verhältnis der Suche (parallele Spiele
    /// 1 zu 50 gegen lange Serien): Viele parallele Spiele verdeckten in der Kurve sonst, dass Serien und enge Spiele weniger werden.
    /// </summary>
    private const double PunkteVorgabeMindestens = 8;

    /// <summary>So lange rechnet eine Kette höchstens (in großen Klassen und auf langsamen Rechnern).</summary>
    private static readonly TimeSpan Hoechstens = TimeSpan.FromSeconds(75);

    private readonly Staffel staffel;
    private readonly Berechnungsoptionen optionen;
    private readonly Abkuehlgewichte gewichte;
    private readonly KernDefinition definition;
    private readonly Thread[] faeden;
    private readonly Action<IReadOnlyList<Spiel>> melden;
    private readonly ManualResetEventSlim weiter = new(true);
    private readonly Lock sperre = new();
    private readonly Abkuehlvorrat vorrat;
    private readonly int kerne;
    private readonly double[] fortschritte;
    private readonly List<bool> beendete = [];
    private IReadOnlyList<Spiel>? eingespielt;
    private long gemeldet = long.MaxValue;
    private long plaene;
    private volatile bool beendet;

    /// <summary>Beginnt die Suche.</summary>
    /// <param name="staffel">Die Staffel; ihr bestehender Plan zählt nicht.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="einteilung">Die Einteilung der Kriterien.</param>
    /// <param name="vorgaben">Kriterien, die nach den Wünschen und vor dem übrigen C kommen.</param>
    /// <param name="kerne">So viele Fäden.</param>
    /// <param name="melden">Bekommt jeden besseren Plan (auf einem Faden der Suche).</param>
    /// <param name="zuerst">Kriterien, die vor der übrigen Pflicht kommen, oder <c>null</c>.</param>
    /// <param name="fadenstart">Wird zu Beginn jedes Fadens auf ihm aufgerufen (Messung der Rechenzeit), oder <c>null</c>.</param>
    public Abkuehlsuche(Staffel staffel, Berechnungsoptionen optionen, Stufeneinteilung einteilung, IEnumerable<Kostenkriterium> vorgaben, int kerne, Action<IReadOnlyList<Spiel>> melden, IReadOnlyCollection<Kostenkriterium>? zuerst = null, Action? fadenstart = null)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(einteilung);
        this.staffel = staffel;
        this.optionen = optionen;
        this.melden = melden;
        this.kerne = Math.Max(1, kerne);
        gewichte = new Abkuehlgewichte(einteilung.Vervollstaendigt(), [.. vorgaben], optionen, zuerst);
        RefPlan vorlage = RefPlan.Laden(staffel with { BestehenderSpielplan = [] }, optionen);
        definition = new KernDefinition(vorlage);
        fortschritte = new double[this.kerne];
        var zufall = new Random();
        Abkuehlkette[] ketten = [.. Enumerable.Range(0, this.kerne).Select(_ => new Abkuehlkette(new KernPlan(vorlage, definition), gewichte, zufall.Next()))];
        vorrat = new Abkuehlvorrat(ketten[0].Bester.Kopie(), zufall, gewichte.WieMeinl, definition.HatKoppeltermine || definition.HatAuswaertsKoppeltermine);
        faeden = [.. ketten.Select((k, nummer) => new Thread(() =>
        {
            fadenstart?.Invoke();
            Rechnen(k, nummer);
        }) { IsBackground = true, Name = "Abkühlen", Priority = ThreadPriority.BelowNormal })];
        foreach (Thread f in faeden)
        {
            f.Start();
        }
    }

    /// <summary>Holt oder setzt das Verfahren neuer Suchen; ändert nur der Vergleich <c>andigen probelauf --vergleich verfahren</c>.</summary>
    public static Suchverfahren Verfahren { get; set; }

    /// <summary>Holt, wie viele Pläne die Suche ungefähr bewertet hat.</summary>
    public long Plaene => Interlocked.Read(ref plaene);

    /// <summary>Holt oder setzt einen Wert, der angibt, ob die Suche ruht.</summary>
    public bool Pausiert
    {
        get => !weiter.IsSet;
        set
        {
            if (value)
            {
                weiter.Reset();
            }
            else
            {
                weiter.Set();
            }
        }
    }

    /// <summary>Ob die Suche zu den Optionen passt: Hin- und Rückrunde werden ganz geplant.</summary>
    /// <param name="optionen">Die Optionen.</param>
    /// <returns><c>true</c>, wenn sie passt.</returns>
    public static bool Passt(Berechnungsoptionen optionen)
    {
        ArgumentNullException.ThrowIfNull(optionen);
        return optionen.Rundenplanung == Rundenplanung.Beide;
    }

    /// <summary>
    /// Was die Verstöße eines Plans nach ihrem Rang wiegen (Peter, 29.12.2026: für die Kurve auf der Seite „Ihr Plan“). Die Suche entscheidet
    /// streng nach dem Rang; ihre eigenen Gewichte sind viel dichter beisammen, damit sie von Plan zu Plan kommt, und ließen in der Kurve ein
    /// paar Pausentage so schwer aussehen wie einen Sperrtermin.
    /// </summary>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="einteilung">Die Einteilung der Suche.</param>
    /// <param name="vorgaben">Kriterien, die nach den Wünschen und vor dem übrigen C kommen.</param>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <returns>Die Punkte, ohne Zuschlag für eine ungleiche Verteilung.</returns>
    public static Planpunkte Rangpunkte(Berechnungsoptionen optionen, Stufeneinteilung einteilung, IReadOnlyCollection<Kostenkriterium> vorgaben, Planbewertung bewertung)
    {
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(einteilung);
        ArgumentNullException.ThrowIfNull(bewertung);
        var g = new Abkuehlgewichte(einteilung.Vervollstaendigt(), vorgaben, optionen);
        double hoechstes = g.Vorgabengewichte.Max();
        double[] gewichte = [.. g.Kriterien.Select((_, i) => g.Raenge[i] switch
        {
            1 => PunkteWunsch,
            2 => Math.Max(PunkteVorgabeMindestens, PunkteVorgabe * g.Vorgabengewichte[i] / hoechstes),
            3 => g.Gewichte[i],
            _ => (double)PunktePflicht,
        })];
        double vereinsintern = g.GewichtVereinsintern == 0 ? 0 : g.RangVereinsintern switch
        {
            1 => PunkteWunsch,
            2 => PunkteVorgabe,
            3 => g.GewichtVereinsintern,
            _ => PunktePflicht,
        };
        double[] anzahl = Stufeneinteilung.Anzahlen(bewertung).Anzahl;
        var je = new Dictionary<Kostenkriterium, double> { [Kostenkriterium.VereinsinterneSpieleAmAnfang] = anzahl[(int)Kostenkriterium.VereinsinterneSpieleAmAnfang] * vereinsintern };
        var mannschaften = new Dictionary<Kostenkriterium, double>[bewertung.Mannschaften.Count];
        for (int t = 0; t < mannschaften.Length; t++)
        {
            mannschaften[t] = [];
        }

        for (int i = 0; i < g.Kriterien.Length; i++)
        {
            Kostenkriterium k = g.Kriterien[i];
            if (i == g.ZeileWiederholt)
            {
                continue;
            }

            je[k] = anzahl[(int)k] * gewichte[i];
            int[] eigene = Gerechtigkeit.JeMannschaft(bewertung, k);
            for (int t = 0; t < eigene.Length; t++)
            {
                mannschaften[t][k] = eigene[t] * gewichte[i];
            }
        }

        return new Planpunkte(je, 0, mannschaften);
    }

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

    /// <summary>Was die Suche gerade tut (Peter, 29.12.2026: Man soll sehen, dass gerechnet wird).</summary>
    /// <returns>Zahlen, der Fortschritt je Kern und die beendeten Versuche.</returns>
    public Suchbewegung Bewegung()
    {
        lock (beendete)
        {
            return new Suchbewegung(Plaene, [.. fortschritte.Select((_, i) => Volatile.Read(ref fortschritte[i]))], [.. beendete]);
        }
    }

    /// <summary>Gibt der Suche einen Plan von anderswo; ist er gut, beginnen die nächsten Ketten auch von ihm aus.</summary>
    /// <param name="plan">Der Plan.</param>
    public void Einspielen(IReadOnlyList<Spiel> plan)
    {
        lock (sperre)
        {
            eingespielt = plan;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        beendet = true;
        weiter.Set();
        foreach (Thread f in faeden)
        {
            f.Join();
        }

        weiter.Dispose();
    }

    /// <summary>Ob das neue Verfahren gilt.</summary>
    /// <param name="wieMeinl">Ob nach den Preisen des Meinl-Generators gewertet wird.</param>
    /// <returns><c>true</c> für das neue.</returns>
    internal static bool IstNeu(bool wieMeinl) => Verfahren == Suchverfahren.Neu || (Verfahren == Suchverfahren.Programm && wieMeinl);

    private void Rechnen(Abkuehlkette kette, int nummer)
    {
        while (!beendet)
        {
            EinspielenPruefen();
            (Loesung Start, double Temperatur, double Strenge, Abkuehlvorrat.Eintrag? Von) anfang;
            lock (sperre)
            {
                anfang = vorrat.Naechster(kerne);
            }

            kette.Strenge(anfang.Strenge);
            kette.Uebernehmen(anfang.Start);
            kette.BestenVergessen();
            if (Abkuehlen(kette, anfang.Temperatur, nummer) is { } besser)
            {
                lock (beendete)
                {
                    beendete.Add(besser);
                }

                lock (sperre)
                {
                    vorrat.Aufnehmen(kette.Bester, kette.BesterWert, anfang.Von is null);
                }
            }
        }
    }

    /// <summary>Kühlt eine Kette von ihrer Temperatur bis <see cref="Kalt"/> ab und meldet unterwegs jeden besseren Plan.</summary>
    /// <returns>Ob sie einen besseren Plan meldete als alle vorher, oder <c>null</c>, wenn sie vorher abbrach (beendet).</returns>
    private bool? Abkuehlen(Abkuehlkette kette, double heiss, int nummer)
    {
        var uhr = Stopwatch.StartNew();
        long vorher = kette.Plaene;
        long gezaehlt = vorher;
        double anteil = 0;
        bool besser = false;
        while (anteil < 1)
        {
            kette.Rechnen(heiss * Math.Pow(Kalt / heiss, anteil), Block);
            Interlocked.Add(ref plaene, kette.Plaene - gezaehlt);
            gezaehlt = kette.Plaene;
            Volatile.Write(ref fortschritte[nummer], anteil);
            if (kette.BesterWert < Interlocked.Read(ref gemeldet))
            {
                besser |= Melden(kette);
            }

            if (!weiter.IsSet)
            {
                uhr.Stop();
                weiter.Wait();
                uhr.Start();
            }

            if (beendet)
            {
                return null;
            }

            anteil = Math.Max((double)(gezaehlt - vorher) / JeKette, uhr.Elapsed / Hoechstens);
        }

        return besser;
    }

    private bool Melden(Abkuehlkette kette)
    {
        lock (sperre)
        {
            if (kette.BesterWert < gemeldet)
            {
                gemeldet = kette.BesterWert;
                melden(Plan(kette.Bester));
                return true;
            }
        }

        return false;
    }

    private void EinspielenPruefen()
    {
        IReadOnlyList<Spiel>? neu;
        lock (sperre)
        {
            neu = eingespielt;
            eingespielt = null;
        }

        if (neu is null)
        {
            return;
        }

        var kette = new Abkuehlkette(new KernPlan(RefPlan.Laden(staffel with { BestehenderSpielplan = neu }, optionen)), gewichte, 0);
        lock (sperre)
        {
            vorrat.Aufnehmen(kette.Bester, kette.BesterWert, vonVorn: false);
            gemeldet = Math.Min(gemeldet, kette.BesterWert);
        }
    }

    private List<Spiel> Plan(Loesung l) => [.. l.Datum.Select((datum, s) => new Spiel(
        datum != 0.0 ? DelphiDatum.ZuDateTime(datum) : null,
        definition.Name[definition.SpielHeim[s]],
        definition.Name[definition.SpielGast[s]],
        string.Empty))];
}
