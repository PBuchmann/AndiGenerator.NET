// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Concurrent;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Application;

/// <summary>
/// Sucht je Kriterium, wie weit es sich höchstens senken lässt (Peter, 29.12.2026: „idealerweise sehen können, wie viel weniger es geht, also
/// wo die Grenze ist“): je eine <see cref="Nachoptimierung"/> mit „höchstens 0“. Die Pflicht bleibt geschützt, die Wünsche nicht. Eine kurze
/// Runde für alle, dann eine längere; jeder gefundene Plan zählt für alle Kriterien. Das Ergebnis ist kein Beweis: Vielleicht geht noch weniger.
/// </summary>
public sealed class Spielraumsuche : IDisposable
{
    /// <summary>So lange rechnet jede Runde je Kriterium: eine kurze für den ersten Eindruck, dann eine gründliche.</summary>
    public static readonly IReadOnlyList<TimeSpan> Rundenzeiten = [TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(40)];

    private readonly Nachoptimierauftrag auftrag;
    private readonly IReadOnlyList<Kostenkriterium> kriterien;
    private readonly IReadOnlyList<TimeSpan> rundenzeiten;
    private readonly int kerne;
    private readonly Lock sperre = new();
    private readonly Dictionary<Kostenkriterium, Spielraum> stand = [];
    private readonly ManualResetEventSlim ende = new();
    private readonly Thread faden;
    private volatile bool fertig;

    /// <summary>Beginnt die Suche.</summary>
    /// <param name="auftrag">Der Plan und wie gerechnet wird.</param>
    /// <param name="kriterien">Die Kriterien, die wichtigsten zuerst.</param>
    /// <param name="jetzt">Je Kriterium die Verstöße im Plan.</param>
    /// <param name="kerne">So viele Fäden zusammen.</param>
    /// <param name="rundenzeiten">Die Zeiten, oder <c>null</c> für <see cref="Rundenzeiten"/>.</param>
    public Spielraumsuche(Nachoptimierauftrag auftrag, IReadOnlyList<Kostenkriterium> kriterien, IReadOnlyDictionary<Kostenkriterium, int> jetzt, int kerne, IReadOnlyList<TimeSpan>? rundenzeiten = null)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        ArgumentNullException.ThrowIfNull(kriterien);
        ArgumentNullException.ThrowIfNull(jetzt);
        this.auftrag = auftrag;
        this.kriterien = kriterien;
        this.kerne = Math.Max(1, kerne);
        this.rundenzeiten = rundenzeiten ?? Rundenzeiten;
        foreach (Kostenkriterium k in kriterien)
        {
            int n = jetzt.GetValueOrDefault(k);
            stand[k] = new Spielraum(k, n, n, 0, null);
        }

        faden = new Thread(Rechnen) { IsBackground = true, Name = "Spielraum" };
        faden.Start();
    }

    /// <summary>Holt einen Wert, der angibt, ob alle Runden zu Ende sind.</summary>
    public bool Fertig => fertig;

    /// <summary>Was bis jetzt bekannt ist.</summary>
    /// <returns>Je Kriterium der Spielraum.</returns>
    public IReadOnlyDictionary<Kostenkriterium, Spielraum> Stand()
    {
        lock (sperre)
        {
            return new Dictionary<Kostenkriterium, Spielraum>(stand);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        ende.Set();
        faden.Join();
        ende.Dispose();
    }

    private void Rechnen()
    {
        int gleichzeitig = Math.Clamp(kerne / 4, 1, Math.Max(1, kriterien.Count));
        foreach (TimeSpan zeit in rundenzeiten)
        {
            // Ohne Puffern: der Reihe nach, die wichtigsten zuerst.
            var reihe = Partitioner.Create(kriterien, EnumerablePartitionerOptions.NoBuffering);
            Parallel.ForEach(reihe, new ParallelOptions { MaxDegreeOfParallelism = gleichzeitig }, k => Senken(k, zeit, Math.Max(1, kerne / gleichzeitig)));
            if (ende.IsSet)
            {
                return;
            }
        }

        fertig = true;
    }

    private void Senken(Kostenkriterium k, TimeSpan zeit, int faeden)
    {
        IReadOnlyList<Spiel>? bekannt;
        lock (sperre)
        {
            bekannt = stand[k].Plan;
            if (stand[k].Moeglich == 0)
            {
                stand[k] = stand[k] with { Runden = stand[k].Runden + 1 };
                return;
            }
        }

        if (ende.IsSet)
        {
            return;
        }

        using var suche = new Nachoptimierung(auftrag, new Dictionary<Kostenkriterium, int> { [k] = 0 }, faeden, bekannt is null ? null : [bekannt]);
        IReadOnlyList<Spiel>? letzter = null;
        for (TimeSpan t = TimeSpan.Zero; t < zeit; t += TimeSpan.FromSeconds(1))
        {
            bool abbruch = ende.Wait(TimeSpan.FromSeconds(1));
            Nachoptimierstand s = suche.Stand();
            if (s.Neu && !ReferenceEquals(s.Plan, letzter))
            {
                letzter = s.Plan;
                Aufnehmen(s, suche.Vorher);
            }

            if (abbruch || s.Merkmale.Anzahl.GetValueOrDefault(k) == 0)
            {
                break;
            }
        }

        lock (sperre)
        {
            stand[k] = stand[k] with { Runden = stand[k].Runden + 1 };
        }
    }

    /// <summary>Merkt sich einen Plan bei jedem Kriterium, bei dem er der beste ist – nur, wenn er keine Pflicht verschlechtert.</summary>
    private void Aufnehmen(Nachoptimierstand s, Planmerkmale alt)
    {
        if (s.Merkmale.Pflicht > alt.Pflicht || auftrag.Einteilung.A.Any(k => s.Merkmale.Anzahl.GetValueOrDefault(k) > alt.Anzahl.GetValueOrDefault(k)))
        {
            return;
        }

        lock (sperre)
        {
            foreach (Kostenkriterium k in kriterien)
            {
                int n = s.Merkmale.Anzahl.GetValueOrDefault(k);
                if (n < stand[k].Moeglich)
                {
                    stand[k] = stand[k] with { Moeglich = n, Plan = s.Plan };
                }
            }
        }
    }
}
