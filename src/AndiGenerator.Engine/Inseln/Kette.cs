// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Die Arbeitsweise eines erfahrenen Klassenleiters als Kette (Peter, 17.11.2026): Erst rechnet der Automodus Pflicht und
/// Wünsche aus, dann versucht er nacheinander bei einigen Kriterien weniger Verstöße – zuerst die, die sich meist gut
/// verbessern lassen (3-Tage-Abstand, zwei Spiele pro Woche), dann den Wechsel von Heim und Auswärts. Jeder Schritt ist eine
/// <see cref="Herausforderung"/> (in kleinen Schritten, ohne Nachteil für Pflicht und Wünsche); was er erreicht, bleibt als
/// weiche Grenze für die folgenden Schritte bestehen.
/// </summary>
public sealed class Kette
{
    private readonly Staffel staffel;
    private readonly Berechnungsoptionen optionen;
    private readonly IReadOnlyList<Kostenkriterium> kriterien;
    private readonly double schritt;
    private readonly TimeSpan schrittzeit;
    private readonly TimeSpan vorlauf;
    private readonly Dictionary<Kostenkriterium, int> erreicht = [];
    private readonly List<Kettenschritt> fertige = [];
    private readonly Lock sperre = new();
    private Herausforderung? aktuell;
    private int index;

    /// <summary>Initialisiert die Kette.</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="kriterien">Die Kriterien in der Reihenfolge der Schritte.</param>
    /// <param name="schritt">Anteil je Schritt (z. B. 0,05).</param>
    /// <param name="schrittzeit">So lange darf ein Schritt dauern.</param>
    /// <param name="vorlauf">So lange rechnet der Automodus zuerst ohne Kette (Pflicht, Wünsche, Glätten).</param>
    /// <param name="weitere">Weiche Grenzen, die von Anfang an gelten, oder <c>null</c>.</param>
    public Kette(Staffel staffel, Berechnungsoptionen optionen, IReadOnlyList<Kostenkriterium> kriterien, double schritt, TimeSpan schrittzeit, TimeSpan vorlauf, IReadOnlyDictionary<Kostenkriterium, int>? weitere = null)
    {
        this.staffel = staffel ?? throw new ArgumentNullException(nameof(staffel));
        this.optionen = optionen ?? throw new ArgumentNullException(nameof(optionen));
        this.kriterien = kriterien ?? throw new ArgumentNullException(nameof(kriterien));
        this.schritt = schritt;
        this.schrittzeit = schrittzeit;
        this.vorlauf = vorlauf;
        foreach ((Kostenkriterium k, int g) in weitere ?? new Dictionary<Kostenkriterium, int>())
        {
            erreicht[k] = g;
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob alle Schritte abgeschlossen sind.</summary>
    public bool Fertig
    {
        get
        {
            lock (sperre)
            {
                return index >= kriterien.Count;
            }
        }
    }

    /// <summary>Die erreichten weichen Grenzen (für einen Lauf, der von hier aus weiterrechnet).</summary>
    /// <returns>Je Kriterium die Grenze.</returns>
    public IReadOnlyDictionary<Kostenkriterium, int> Erreicht()
    {
        lock (sperre)
        {
            var grenzen = new Dictionary<Kostenkriterium, int>(erreicht);
            if (aktuell is { Erreicht: int e })
            {
                grenzen[aktuell.Kriterium] = e;
            }

            return grenzen;
        }
    }

    /// <summary>Der Stand jedes Schritts: abgeschlossene, der laufende und die noch offenen.</summary>
    /// <returns>Die Schritte in ihrer Reihenfolge.</returns>
    public IReadOnlyList<Kettenschritt> Schritte()
    {
        lock (sperre)
        {
            var liste = new List<Kettenschritt>(fertige);
            if (aktuell is { } h && index < kriterien.Count)
            {
                liste.Add(Schrittstand(h, aktiv: true, fertig: false));
            }

            int offen = aktuell is null ? index : index + 1;
            liste.AddRange(kriterien.Skip(offen).Select(k => new Kettenschritt(k, null, null, null, false, false, string.Empty)));
            return liste;
        }
    }

    /// <summary>Prüft den besten Plan: führt den laufenden Schritt weiter und beginnt den nächsten, wenn er abgeschlossen ist.</summary>
    /// <param name="optimierer">Der Optimierer.</param>
    /// <param name="jetzt">Zeit seit dem Start des Laufs.</param>
    /// <returns>Eine Meldung, wenn sich etwas geändert hat, sonst <c>null</c>.</returns>
    public string? Pruefen(Inseloptimierer optimierer, TimeSpan jetzt)
    {
        ArgumentNullException.ThrowIfNull(optimierer);
        lock (sperre)
        {
            if (index >= kriterien.Count || jetzt < vorlauf)
            {
                return null;
            }

            aktuell ??= Neu(jetzt);
            string? meldung = aktuell.Pruefen(optimierer, jetzt);
            if (!aktuell.Fertig)
            {
                return meldung;
            }

            // Abgeschlossen: das Erreichte bleibt als weiche Grenze, dann der nächste Schritt.
            if (aktuell.Erreicht is int e)
            {
                erreicht[aktuell.Kriterium] = e;
            }

            fertige.Add(Schrittstand(aktuell, aktiv: false, fertig: true));
            index++;
            aktuell = null;
            optimierer.WeicheGrenzenSetzen(erreicht);
            return meldung;
        }
    }

    private static Kettenschritt Schrittstand(Herausforderung h, bool aktiv, bool fertig) =>
        new(h.Kriterium, h.Startwert, h.Erreicht, h.NichtErreicht, aktiv, fertig, h.Schritte());

    private Herausforderung Neu(TimeSpan jetzt) =>
        new(staffel, optionen, kriterien[index], schritt, schrittzeit, jetzt, new Dictionary<Kostenkriterium, int>(erreicht));
}
