// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Kern;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Engine.Schranke;
using AndiGenerator.Engine.Turniere;

namespace AndiGenerator.Application;

/// <summary>
/// Rechnet von einem Plan aus einen neuen, der Vorgaben des Klassenleiters einhält (Peter, 29.12.2026: „per Schieberegler regeln können, wo
/// man hin möchte … und versucht die noch freien Parameter nach Qualitätsanforderung so gut wie möglich zu bekommen“): höchstens so viele
/// Verstöße je Kriterium, vor allen Wünschen; keine Pflicht wird schlechter als im Plan, und alles Übrige zählt wie beim Rechnen. Löser und
/// Abkühlsuche rechnen nebeneinander und geben sich ihre Pläne weiter.
/// </summary>
public sealed class Nachoptimierung : IDisposable
{
    private readonly Nachoptimierauftrag auftrag;
    private readonly Stopwatch uhr = Stopwatch.StartNew();
    private readonly Lock sperre = new();
    private readonly Abkuehlsuche suche;
    private readonly Thread? loeserfaden;
    private readonly ManualResetEventSlim bereit = new();
    private long rang;
    private volatile bool beendet;
    private IReadOnlyList<Spiel>? plan;
    private Planmerkmale? merkmale;
    private TimeSpan gefunden;

    /// <summary>Beginnt zu rechnen.</summary>
    /// <param name="auftrag">Der Plan und wie gerechnet wird.</param>
    /// <param name="grenzen">Je Kriterium höchstens so viele Verstöße.</param>
    /// <param name="kerne">So viele Fäden.</param>
    /// <param name="weitere">Weitere Pläne als Anfang, z. B. solche, die eine Grenze schon einhalten (<see cref="Spielraumsuche"/>).</param>
    public Nachoptimierung(Nachoptimierauftrag auftrag, IReadOnlyDictionary<Kostenkriterium, int> grenzen, int kerne, IEnumerable<IReadOnlyList<Spiel>>? weitere = null)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        ArgumentNullException.ThrowIfNull(grenzen);
        this.auftrag = auftrag;
        Vorher = Zaehlen(auftrag.Plan);

        // Die Pflicht des Plans ist geschützt, jedes Kriterium für sich.
        var alle = new Dictionary<Kostenkriterium, int>(grenzen);
        foreach (Kostenkriterium k in auftrag.Einteilung.A.Where(Stufeneinteilung.HatAnzahl))
        {
            int jetzt = Vorher.Anzahl.GetValueOrDefault(k);
            alle[k] = alle.TryGetValue(k, out int g) ? Math.Min(g, jetzt) : jetzt;
        }

        // Der Löser hält die Grenzen fest ein; die Abkühlsuche senkt daneben den Rest.
        bool mitLoeser = Stufenschranke.Verfuegbar;
        IReadOnlyList<IReadOnlyList<Spiel>> anfang = [auftrag.Plan, .. weitere ?? []];
        int suchkerne = mitLoeser ? Math.Max(1, kerne / 2) : kerne;
        suche = new Abkuehlsuche(
            auftrag.Staffel,
            auftrag.Optionen,
            auftrag.Einteilung,
            auftrag.Vorgaben,
            suchkerne,
            VonDerSuche,
            Loesergruppen.Zuerst(alle),
            grenzen: alle,
            anfang: anfang);
        rang = suche.Rang(auftrag.Plan);
        bereit.Set();
        foreach (IReadOnlyList<Spiel> a in anfang.Skip(1))
        {
            Aufnehmen(a, vomLoeser: false);
        }

        if (mitLoeser)
        {
            IReadOnlyList<Spiel> von = Stand().Plan;
            loeserfaden = new Thread(() => LoeserRechnet(von, grenzen, Cpsatbruecke.FuerKerne(kerne))) { IsBackground = true, Name = "Nachoptimieren" };
            loeserfaden.Start();
        }
    }

    /// <summary>Holt die Kennzahlen des Plans, von dem es ausging.</summary>
    public Planmerkmale Vorher { get; }

    /// <summary>Holt oder setzt einen Wert, der angibt, ob die Rechnung ruht.</summary>
    public bool Pausiert
    {
        get => suche.Pausiert;
        set => suche.Pausiert = value;
    }

    /// <summary>Der beste Plan bis jetzt.</summary>
    /// <returns>Der Stand; ohne besseren Plan der, von dem es ausging.</returns>
    public Nachoptimierstand Stand()
    {
        lock (sperre)
        {
            return new Nachoptimierstand(uhr.Elapsed, uhr.Elapsed - gefunden, plan ?? auftrag.Plan, merkmale ?? Vorher, plan is not null);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        beendet = true;
        loeserfaden?.Join();
        suche.Dispose();
        bereit.Dispose();
    }

    /// <summary>Die Fäden der Suche laufen schon, bevor der Vergleichswert feststeht; so lange warten ihre Pläne.</summary>
    private void VonDerSuche(IReadOnlyList<Spiel> neu)
    {
        bereit.Wait();
        Aufnehmen(neu, vomLoeser: false);
    }

    private void LoeserRechnet(IReadOnlyList<Spiel> von, IReadOnlyDictionary<Kostenkriterium, int> grenzen, ISchrankenloeser loeser) =>
        Ligaschranke.Nachbessern(
            auftrag.Staffel,
            auftrag.Optionen,
            loeser,
            auftrag.Einteilung,
            auftrag.Vorgaben,
            von,
            grenzen,
            new Laufzeitregel(TimeSpan.FromHours(1), TimeSpan.FromHours(1), TimeSpan.FromHours(1)),
            () => beendet,
            p => Aufnehmen(p, vomLoeser: true));

    private void Aufnehmen(IReadOnlyList<Spiel> neu, bool vomLoeser)
    {
        long r = suche.Rang(neu);
        if (r >= Interlocked.Read(ref rang))
        {
            return;
        }

        Planmerkmale m = Zaehlen(neu);
        lock (sperre)
        {
            if (r >= rang)
            {
                return;
            }

            rang = r;
            plan = neu;
            merkmale = m;
            gefunden = uhr.Elapsed;
        }

        if (vomLoeser)
        {
            suche.Einspielen(neu);
        }
    }

    private Planmerkmale Zaehlen(IReadOnlyList<Spiel> p) =>
        Planmerkmale.Aus(Referenzbewertung.Bewerten(auftrag.Staffel with { BestehenderSpielplan = p }, auftrag.Optionen), auftrag.Einteilung);
}
