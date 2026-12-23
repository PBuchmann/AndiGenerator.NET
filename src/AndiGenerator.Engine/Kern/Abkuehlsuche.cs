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
/// Viele Pläne kühlen gemeinsam ab (Peter, 23.12.2026: genetischer Algorithmus und Simulated Annealing zusammen, „ich will den besten Plan in
/// einem Durchlauf“): Jeder ist eine <see cref="Abkuehlkette"/>, je acht bilden eine <see cref="Abkuehlgruppe"/>. Pflicht und Wünsche löst
/// CP-SAT besser; von seinen Plänen aus senkt diese Suche den Rest. Die Fäden rechnen mit niedriger Priorität.
/// </summary>
public sealed class Abkuehlsuche : IDisposable
{
    /// <summary>So viele Ketten hat eine Gruppe.</summary>
    private const int JeGruppe = 8;

    /// <summary>So viele Temperaturschritte hat eine Runde.</summary>
    private const int Schritte = 100;

    /// <summary>So viele Züge macht eine Kette, bevor sie auf die Uhr sieht.</summary>
    private const int Block = 1000;

    /// <summary>So lange dauert eine Runde.</summary>
    private static readonly TimeSpan Rundendauer = TimeSpan.FromSeconds(40);

    private readonly Staffel staffel;
    private readonly Berechnungsoptionen optionen;
    private readonly Abkuehlgewichte gewichte;
    private readonly KernDefinition definition;
    private readonly Abkuehlgruppe[] gruppen;
    private readonly Thread[] faeden;
    private readonly Barrier barriere;
    private readonly Action<IReadOnlyList<Spiel>> melden;
    private readonly ManualResetEventSlim weiter = new(true);
    private readonly Lock sperre = new();
    private IReadOnlyList<Spiel>? eingespielt;
    private (Loesung Plan, long Wert)? bester;
    private Abkuehlkette[] rechnende;
    private int schritt;
    private int naechste;
    private volatile int kerne;
    private volatile bool beendet;

    /// <summary>Beginnt die Suche.</summary>
    /// <param name="staffel">Die Staffel; ihr bestehender Plan zählt nicht.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="einteilung">Die Einteilung der Kriterien.</param>
    /// <param name="vorgaben">Kriterien, die nach den Wünschen und vor dem übrigen C kommen.</param>
    /// <param name="kerne">So viele Fäden.</param>
    /// <param name="melden">Bekommt jeden besseren Plan (auf einem Faden der Suche).</param>
    public Abkuehlsuche(Staffel staffel, Berechnungsoptionen optionen, Stufeneinteilung einteilung, IEnumerable<Kostenkriterium> vorgaben, int kerne, Action<IReadOnlyList<Spiel>> melden)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        ArgumentNullException.ThrowIfNull(optionen);
        ArgumentNullException.ThrowIfNull(einteilung);
        this.staffel = staffel;
        this.optionen = optionen;
        this.melden = melden;
        this.kerne = Math.Max(1, kerne);
        gewichte = new Abkuehlgewichte(einteilung.Vervollstaendigt(), [.. vorgaben], optionen);
        RefPlan vorlage = RefPlan.Laden(staffel with { BestehenderSpielplan = [] }, optionen);
        definition = new KernDefinition(vorlage);
        var zufall = new Random();
        gruppen = [.. Enumerable.Range(0, Gruppen(this.kerne)).Select(_ => new Abkuehlgruppe(
            [.. Enumerable.Range(0, JeGruppe).Select(_ => new Abkuehlkette(new KernPlan(vorlage, definition), gewichte, zufall.Next()))],
            zufall.Next()))];
        rechnende = [.. gruppen.SelectMany(g => g.Ketten)];
        barriere = new Barrier(this.kerne, _ => Weiter());
        faeden = [.. Enumerable.Range(0, this.kerne).Select(i => new Thread(() => Rechnen(i)) { IsBackground = true, Name = "Abkühlen", Priority = ThreadPriority.BelowNormal })];
        foreach (Thread f in faeden)
        {
            f.Start();
        }
    }

    /// <summary>Holt, wie viele Pläne die Suche ungefähr bewertet hat.</summary>
    public long Plaene => gruppen.Sum(g => g.Ketten.Sum(k => k.Plaene));

    /// <summary>Holt oder setzt, wie viele Fäden höchstens rechnen.</summary>
    public int Kerngrenze
    {
        get => kerne;
        set => kerne = Math.Clamp(value, 1, faeden.Length);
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

    /// <summary>Gibt der Suche einen Plan von anderswo; ist er besser, geht die nächste Runde von ihm aus.</summary>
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

        barriere.Dispose();
        weiter.Dispose();
    }

    /// <summary>Mindestens zwei Gruppen, auf großen Rechnern eine je vier Kerne: So bekommt jede Kette genug Rechenzeit.</summary>
    private static int Gruppen(int kerne) => Math.Max(2, kerne / 4);

    private void Rechnen(int nummer)
    {
        while (!beendet)
        {
            if (nummer < kerne)
            {
                int i;
                while (!beendet && (i = Interlocked.Increment(ref naechste) - 1) < rechnende.Length)
                {
                    Abkuehlen(rechnende[i], gruppen[i / JeGruppe].Temperatur);
                }
            }

            barriere.SignalAndWait();
            weiter.Wait();
        }

        barriere.RemoveParticipant();
    }

    /// <summary>Eine Kette rechnet ihren Anteil des Temperaturschritts; so dauert eine Runde auf jedem Rechner etwa gleich lang.</summary>
    private void Abkuehlen(Abkuehlkette kette, double temperatur)
    {
        var uhr = Stopwatch.StartNew();
        TimeSpan anteil = Rundendauer * kerne / (Schritte * rechnende.Length);
        do
        {
            kette.Rechnen(temperatur, Block);
        }
        while (!beendet && uhr.Elapsed < anteil);
    }

    /// <summary>Nach jedem Temperaturschritt, während alle Fäden warten: melden, abkühlen, nach dem letzten eine neue Runde beginnen.</summary>
    private void Weiter()
    {
        naechste = 0;
        if (beendet)
        {
            return;
        }

        Abkuehlkette beste = rechnende.MinBy(k => k.BesterWert)!;
        if (bester is not { } b || beste.BesterWert < b.Wert)
        {
            bester = (beste.Bester.Kopie(), beste.BesterWert);
            melden(Plan(beste.Bester));
        }

        IEnumerable<Abkuehlgruppe> aktive = gruppen.Take(rechnende.Length / JeGruppe);
        if (++schritt < Schritte)
        {
            foreach (Abkuehlgruppe g in aktive)
            {
                g.Abkuehlen((double)schritt / (Schritte - 1));
            }

            return;
        }

        schritt = 0;
        long eigener = Abkuehlkette.Vorrang(rechnende.Min(k => k.BesterWert));
        EinspielenPruefen();
        bool zurueck = bester is { } x && Abkuehlkette.Vorrang(x.Wert) < eigener;
        rechnende = [.. gruppen.Take(Gruppen(kerne)).SelectMany(g => g.Ketten)];
        foreach (Abkuehlgruppe g in gruppen.Take(Gruppen(kerne)))
        {
            g.NeueRunde(bester.Value.Plan, zurueck);
        }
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
        if (bester is not { } b || kette.BesterWert < b.Wert)
        {
            bester = (kette.Bester, kette.BesterWert);
        }
    }

    private List<Spiel> Plan(Loesung l) => [.. l.Datum.Select((datum, s) => new Spiel(
        datum != 0.0 ? DelphiDatum.ZuDateTime(datum) : null,
        definition.Name[definition.SpielHeim[s]],
        definition.Name[definition.SpielGast[s]],
        string.Empty))];
}
