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
/// (<see cref="Abkuehlvorrat"/>). Nach ein paar Sekunden sind ihre Pläne gut; die letzten Verstöße gegen Pflicht und Wünsche behebt in
/// schweren Klassen CP-SAT, und von seinen Plänen aus senkt diese Suche den Rest. Die Fäden rechnen mit niedriger Priorität.
/// </summary>
public sealed class Abkuehlsuche : IDisposable
{
    /// <summary>So viele Strafpunkte zählt ein Spiel ohne gültigen Termin: mehr als alles, was ein Plan mit allen Spielen verletzt.</summary>
    public const int PunkteOhneTermin = 100_000_000;

    /// <summary>So viele Strafpunkte zählt ein Verstoß gegen die Pflicht (<see cref="Strafpunkte"/>).</summary>
    public const int PunktePflicht = 10_000_000;

    /// <summary>Temperatur am Ende einer Kette, in Tagen zu langer Pause; darunter wird kaum noch etwas besser.</summary>
    internal const double Kalt = 2.5;

    /// <summary>So viel ihrer Züge macht eine Kette, bevor sie rasch ganz abkühlt.</summary>
    internal const double Langsam = 0.8;

    /// <summary>So viele Züge macht eine Kette, bevor sie auf Uhr und Temperatur sieht.</summary>
    private const int Block = 2000;

    /// <summary>Was <see cref="Meinlwertung.Pflichtpreis"/> in Tagen zu langer Pause misst: rund 18.500 Punkte je Sperrtermin.</summary>
    private const int Pflichtpreiseinheit = 300;

    /// <summary>
    /// So viele Strafpunkte zählt die leichteste Vorgabe, ein paralleles Spiel: so viel wie hundert Tage zu lange Pause. Der Feinschliff soll
    /// in der Zahl zu sehen sein; in vielen Klassen unterscheiden sich die Pläne nur dort.
    /// </summary>
    private const int PunkteJeVorgabe = 100;

    /// <summary>So oft sieht ein wartender Faden nach, ob er wieder rechnen soll.</summary>
    private static readonly TimeSpan Ruhetakt = TimeSpan.FromMilliseconds(100);

    /// <summary>So lange rechnet eine Kette höchstens (in großen Klassen und auf langsamen Rechnern).</summary>
    private static readonly TimeSpan Hoechstens = TimeSpan.FromSeconds(30);

    private readonly Staffel staffel;
    private readonly Berechnungsoptionen optionen;
    private readonly Schnelldaten daten;
    private readonly Abkuehlgewichte gewichte;
    private readonly Thread[] faeden;
    private readonly Action<IReadOnlyList<Spiel>> melden;
    private readonly ManualResetEventSlim weiter = new(true);
    private readonly Lock sperre = new();
    private readonly Abkuehlvorrat vorrat;
    private readonly int kerne;
    private readonly double[] fortschritte;
    private readonly int[]?[] uebernommen;
    private readonly List<bool> beendete = [];
    private readonly Queue<IReadOnlyList<Spiel>> eingespielt = [];
    private int[]? zuGlaetten;
    private long gemeldet = long.MaxValue;
    private long plaene;
    private volatile bool beendet;
    private volatile int aktiv = int.MaxValue;

    /// <summary>Beginnt die Suche.</summary>
    /// <param name="staffel">Die Staffel; ihr bestehender Plan zählt nicht.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="einteilung">Die Einteilung der Kriterien.</param>
    /// <param name="vorgaben">Kriterien, die nach den Wünschen und vor dem übrigen C kommen.</param>
    /// <param name="kerne">So viele Fäden.</param>
    /// <param name="melden">Bekommt jeden besseren Plan (auf einem Faden der Suche).</param>
    /// <param name="zuerst">Kriterien, die vor der übrigen Pflicht kommen, oder <c>null</c>.</param>
    /// <param name="fadenstart">Wird zu Beginn jedes Fadens auf ihm aufgerufen (Messung der Rechenzeit), oder <c>null</c>.</param>
    /// <param name="grenzen">Je Kriterium höchstens so viele Verstöße (<see cref="Abkuehlgewichte.Grenzen"/>), oder <c>null</c>.</param>
    /// <param name="anfang">Pläne, von denen aus sie beginnt statt von leeren; gemeldet wird nur, was besser ist. Oder <c>null</c>.</param>
    public Abkuehlsuche(Staffel staffel, Berechnungsoptionen optionen, Stufeneinteilung einteilung, IEnumerable<Kostenkriterium> vorgaben, int kerne, Action<IReadOnlyList<Spiel>> melden, IReadOnlyCollection<Kostenkriterium>? zuerst = null, Action? fadenstart = null, IReadOnlyDictionary<Kostenkriterium, int>? grenzen = null, IReadOnlyList<IReadOnlyList<Spiel>>? anfang = null)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(einteilung);
        this.staffel = staffel;
        this.optionen = optionen;
        this.melden = melden;
        this.kerne = Math.Max(1, kerne);
        gewichte = new Abkuehlgewichte(einteilung.Vervollstaendigt(), [.. vorgaben], optionen, zuerst, grenzen);
        RefPlan vorlage = RefPlan.Laden(staffel with { BestehenderSpielplan = [] }, optionen);
        fortschritte = new double[this.kerne];
        uebernommen = new int[this.kerne][];
        var zufall = new Random();
        daten = new Schnelldaten(Schnelldaten.Bereinigt(new KernPlan(vorlage)), gewichte);
        Abkuehlkette[] ketten = [.. Enumerable.Range(0, this.kerne).Select(_ => new Abkuehlkette(daten, zufall.Next()))];
        vorrat = new Abkuehlvorrat([.. ketten[0].Bester], zufall, gewichte.Unterwegs(), kuehl: gewichte.WieMeinl && daten.Heimpaare.Length == 0 && daten.Auswaertspaare.Length == 0);
        if (anfang is { Count: > 0 })
        {
            foreach (IReadOnlyList<Spiel> a in anfang)
            {
                eingespielt.Enqueue(a);
            }

            EinspielenPruefen();
            vorrat.MitPlaenenBeginnen(this.kerne);
        }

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

    /// <summary>Holt, wie viele Pläne die Suche ungefähr bewertet hat.</summary>
    public long Plaene => Interlocked.Read(ref plaene);

    /// <summary>Holt oder setzt, wie viele ihrer Fäden rechnen; die übrigen warten (zuerst alle).</summary>
    public int Aktiv
    {
        get => Math.Min(aktiv, kerne);
        set => aktiv = Math.Max(1, value);
    }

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
    /// <param name="je">Was ein Verstoß je nach Rang wiegt.</param>
    /// <returns>Die Punkte, ohne Zuschlag für eine ungleiche Verteilung.</returns>
    public static Planpunkte Rangpunkte(Berechnungsoptionen optionen, Stufeneinteilung einteilung, IReadOnlyCollection<Kostenkriterium> vorgaben, Planbewertung bewertung, Ranggewichte je)
    {
        ArgumentNullException.ThrowIfNull(je);
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(einteilung);
        ArgumentNullException.ThrowIfNull(bewertung);
        var g = new Abkuehlgewichte(einteilung.Vervollstaendigt(), vorgaben, optionen);
        double hoechstes = g.Vorgabengewichte.Max();
        return Gewogen(g, bewertung, (rang, gewicht, vorgabe) => rang switch
        {
            1 => je.Wunsch,
            2 => Math.Max(je.VorgabeMindestens, je.Vorgabe * vorgabe / hoechstes),
            3 => gewicht,
            _ => je.Pflicht,
        });
    }

    /// <summary>
    /// Die Strafpunkte eines Plans, damit man Pläne mit einer Zahl vergleichen kann (Peter, 01.01.2027: „eine Punktzahl pro Plan“); weniger ist
    /// besser. Sie folgen dem Rang der Suche: Im Feinschliff zählt ein Tag zu lange Pause 1, eine Vorgabe ihr Gewicht mal
    /// <see cref="PunkteJeVorgabe"/> (parallele Spiele 100, lange Serien 5.000), ein offener Wunsch 500.000 und ein Verstoß gegen die Pflicht
    /// <see cref="PunktePflicht"/>. Auch der Löser rechnet in diesen Verhältnissen; was er beweist, ist eine Grenze für diese Punkte.
    /// </summary>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="einteilung">Die Einteilung der Suche.</param>
    /// <param name="vorgaben">Kriterien, die nach den Wünschen und vor dem übrigen C kommen.</param>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <returns>Die Punkte; was sich keinem Kriterium einfach zurechnen lässt (ungleiche Verteilung, jeder weitere Ausweichtermin), steht unter „Verteilung“.</returns>
    public static Planpunkte Strafpunkte(Berechnungsoptionen optionen, Stufeneinteilung einteilung, IReadOnlyCollection<Kostenkriterium> vorgaben, Planbewertung bewertung)
    {
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(einteilung);
        ArgumentNullException.ThrowIfNull(bewertung);
        var g = new Abkuehlgewichte(einteilung.Vervollstaendigt(), vorgaben, optionen);
        Planpunkte punkte = Gewogen(g, bewertung, (rang, gewicht, vorgabe) => rang switch
        {
            1 => Stufeneinteilung.Vorangewicht * PunkteJeVorgabe,
            2 => vorgabe * PunkteJeVorgabe,
            3 => gewicht,
            _ => PunktePflicht,
        });
        double weitere = g.ZeileWiederholt < 0
            ? 0
            : PunkteJeVorgabe * g.Vorgabengewichte[g.ZeileWiederholt] * Gerechtigkeit.JeMannschaft(bewertung, g.Kriterien[g.ZeileWiederholt]).Sum(n => Math.Max(0, n - 1));
        return punkte with { Verteilung = weitere + (g.Gerecht ? Gerechtigkeit.Zuschlag(Gerechtigkeit.Lasten(bewertung), g.WieMeinl) : 0) };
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
        return Abkuehlkette.AusPlan(RefPlan.Laden(staffel with { BestehenderSpielplan = plan }, optionen), gewichte, 0).BesterWert % 1_000_000;
    }

    /// <summary>Was die Suche gerade tut (Peter, 29.12.2026: Man soll sehen, dass gerechnet wird).</summary>
    /// <returns>Zahlen, der Fortschritt je Kern und die beendeten Versuche.</returns>
    public Suchbewegung Bewegung()
    {
        lock (beendete)
        {
            return new Suchbewegung(Plaene, [.. fortschritte.Take(Aktiv).Select((_, i) => Volatile.Read(ref fortschritte[i]))], [.. beendete]);
        }
    }

    /// <summary>Wie gut ein Plan nach den Regeln dieser Suche ist, mit ihren Grenzen; kleiner ist besser.</summary>
    /// <param name="plan">Der Plan.</param>
    /// <returns>Der Rangwert.</returns>
    public long Rang(IReadOnlyList<Spiel> plan) => KetteAus(plan).BesterWert;

    /// <summary>Gibt der Suche einen Plan von anderswo; ist er gut, beginnen die nächsten Ketten auch von ihm aus.</summary>
    /// <param name="plan">Der Plan.</param>
    public void Einspielen(IReadOnlyList<Spiel> plan)
    {
        lock (sperre)
        {
            eingespielt.Enqueue(plan);
        }
    }

    /// <summary>
    /// Gibt der Suche einen Plan des Lösers, der bei der Pflicht oder beim Teuren (Koppeln, lange Serien) besser ist als ihr bester, insgesamt
    /// aber noch nicht: Um Pausen und Wechsel kümmert sich der Löser dabei nicht, und der Plan ginge sonst verloren (31.12.2026,
    /// Verbandsoberliga: Der bewiesen beste Plan bei den Koppeln war nach 70 Sekunden da, gezeigt wurde bis zum Ende ein schlechterer). Ein
    /// Faden bricht seine Kette ab und glättet ihn sofort. Nur bei der Wertung wie Meinl nötig; sonst geht das Teure immer vor.
    /// </summary>
    /// <param name="plan">Der Plan.</param>
    public void Glaetten(IReadOnlyList<Spiel> plan)
    {
        if (!gewichte.WieMeinl || beendet)
        {
            return;
        }

        int[]? bisher;
        lock (sperre)
        {
            bisher = vorrat.BesterPlan;
        }

        if (bisher is null || Teures(plan) < Teures(daten.Plan(bisher)))
        {
            Interlocked.Exchange(ref zuGlaetten, Schnelldaten.Bereinigt(new KernPlan(RefPlan.Laden(staffel with { BestehenderSpielplan = plan }, optionen))).Wunsch);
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

    /// <summary>Was die Verstöße eines Plans wiegen, je Kriterium und je Mannschaft.</summary>
    /// <param name="g">Die Gewichte der Suche.</param>
    /// <param name="bewertung">Die Bewertung des Plans.</param>
    /// <param name="wert">Was ein Verstoß wiegt, aus Rang, Gewicht unterwegs und Gewicht als Vorgabe.</param>
    private static Planpunkte Gewogen(Abkuehlgewichte g, Planbewertung bewertung, Func<int, int, int, double> wert)
    {
        double[] anzahl = Stufeneinteilung.Anzahlen(bewertung).Anzahl;
        double vereinsintern = g.GewichtVereinsintern == 0 ? 0 : wert(g.RangVereinsintern, g.GewichtVereinsintern, 1);
        var punkte = new Dictionary<Kostenkriterium, double> { [Kostenkriterium.VereinsinterneSpieleAmAnfang] = anzahl[(int)Kostenkriterium.VereinsinterneSpieleAmAnfang] * vereinsintern };
        Dictionary<Kostenkriterium, double>[] mannschaften = [.. bewertung.Mannschaften.Select(_ => new Dictionary<Kostenkriterium, double>())];
        for (int i = 0; i < g.Kriterien.Length; i++)
        {
            if (i == g.ZeileWiederholt)
            {
                continue;
            }

            Kostenkriterium k = g.Kriterien[i];
            double gewicht = wert(g.Raenge[i], g.Gewichte[i], g.Vorgabengewichte[i]);
            punkte[k] = anzahl[(int)k] * gewicht;
            int[] eigene = Gerechtigkeit.JeMannschaft(bewertung, k);
            for (int t = 0; t < eigene.Length; t++)
            {
                mannschaften[t][k] = eigene[t] * gewicht;
            }
        }

        return new Planpunkte(punkte, 0, mannschaften);
    }

    private void Rechnen(Abkuehlkette kette, int nummer)
    {
        while (!beendet)
        {
            EinspielenPruefen();
            int[]? glaetten = uebernommen[nummer] ?? Interlocked.Exchange(ref zuGlaetten, null);
            uebernommen[nummer] = null;
            (int[] Start, double Heiss, double Mitte, long Zuege, double Strenge, Abkuehlvorrat.Eintrag? Von) anfang;
            lock (sperre)
            {
                anfang = glaetten is null ? vorrat.Naechster(kerne) : Abkuehlvorrat.Glaetten(glaetten);
            }

            kette.Strenge(anfang.Strenge);
            kette.Uebernehmen(anfang.Start);
            kette.BestenVergessen();
            if (Abkuehlen(kette, anfang.Heiss, anfang.Mitte, anfang.Zuege, nummer, unterbrechbar: glaetten is null) is { } besser)
            {
                lock (beendete)
                {
                    beendete.Add(besser);
                }

                lock (sperre)
                {
                    vorrat.Aufnehmen(kette.Bester, kette.BesterWert, anfang.Von is null && glaetten is null, glaetten is not null || anfang.Von is { VomLoeser: true });
                }
            }
        }
    }

    /// <summary>Kühlt eine Kette von ihrer Temperatur bis <see cref="Kalt"/> ab und meldet unterwegs jeden besseren Plan.</summary>
    /// <returns>Ob sie einen besseren Plan meldete als alle vorher, oder <c>null</c>, wenn sie vorher abbrach (beendet oder ein Plan zu glätten).</returns>
    private bool? Abkuehlen(Abkuehlkette kette, double heiss, double mitte, long zuege, int nummer, bool unterbrechbar)
    {
        var uhr = Stopwatch.StartNew();
        long vorher = kette.Zuege;
        long gezaehlt = kette.Bewertet;
        double anteil = 0;
        bool besser = false;
        while (anteil < 1)
        {
            double temperatur = anteil < Langsam
                ? heiss * Math.Pow(mitte / heiss, anteil / Langsam)
                : mitte * Math.Pow(Kalt / mitte, (anteil - Langsam) / (1 - Langsam));
            kette.Rechnen(temperatur, Block);
            Interlocked.Add(ref plaene, kette.Bewertet - gezaehlt);
            gezaehlt = kette.Bewertet;
            Volatile.Write(ref fortschritte[nummer], anteil);
            if (kette.BesterWert < Interlocked.Read(ref gemeldet))
            {
                besser |= Melden(kette);
            }

            if (!weiter.IsSet || nummer >= aktiv)
            {
                uhr.Stop();
                Warten(nummer);
                uhr.Start();
            }

            // Nur ein Faden nimmt den Plan, die übrigen rechnen weiter.
            if (beendet || (unterbrechbar && Volatile.Read(ref zuGlaetten) is not null && (uebernommen[nummer] = Interlocked.Exchange(ref zuGlaetten, null)) is not null))
            {
                return null;
            }

            anteil = Math.Max((double)(kette.Zuege - vorher) / zuege, uhr.Elapsed / Hoechstens);
        }

        return besser;
    }

    /// <summary>Was die Pflicht und das Teure in einem Plan kosten (<see cref="Meinlwertung.Teuer"/>); Pausen, Wechsel und enge Spiele zählen nicht.</summary>
    private double Teures(IReadOnlyList<Spiel> plan)
    {
        double[] anzahl = Stufeneinteilung.Anzahlen(Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, optionen)).Anzahl;
        double summe = 0;
        for (int i = 0; i < gewichte.Kriterien.Length; i++)
        {
            bool fein = gewichte.Raenge[i] == 3;
            if (!fein || gewichte.Gewichte[i] >= Meinlwertung.Teuer)
            {
                summe += anzahl[(int)gewichte.Kriterien[i]] * (fein ? gewichte.Gewichte[i] : 1e6 + (Pflichtpreiseinheit * Meinlwertung.Pflichtpreis(gewichte.Kriterien[i])));
            }
        }

        return summe;
    }

    /// <summary>Wartet, solange die Suche ruht oder dieser Faden nicht rechnen soll.</summary>
    private void Warten(int nummer)
    {
        weiter.Wait();
        while (nummer >= aktiv && !beendet)
        {
            Thread.Sleep(Ruhetakt);
        }
    }

    private bool Melden(Abkuehlkette kette)
    {
        lock (sperre)
        {
            if (kette.BesterWert < gemeldet)
            {
                gemeldet = kette.BesterWert;
                melden(daten.Plan(kette.Bester));
                return true;
            }
        }

        return false;
    }

    private void EinspielenPruefen()
    {
        while (true)
        {
            IReadOnlyList<Spiel>? neu;
            lock (sperre)
            {
                if (!eingespielt.TryDequeue(out neu))
                {
                    return;
                }
            }

            Abkuehlkette kette = KetteAus(neu);
            lock (sperre)
            {
                vorrat.Aufnehmen(kette.Bester, kette.BesterWert, vonVorn: false);
                gemeldet = Math.Min(gemeldet, kette.BesterWert);
            }
        }
    }

    /// <summary>Eine Kette, deren bester Plan dieser ist; ungültige Termine fallen weg.</summary>
    private Abkuehlkette KetteAus(IReadOnlyList<Spiel> plan)
    {
        var kette = new Abkuehlkette(daten, 0);
        kette.Uebernehmen(Schnelldaten.Bereinigt(new KernPlan(RefPlan.Laden(staffel with { BestehenderSpielplan = plan }, optionen))).Wunsch);
        kette.BestenVergessen();
        return kette;
    }
}
