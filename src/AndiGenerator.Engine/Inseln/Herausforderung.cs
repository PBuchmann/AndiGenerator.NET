// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Weniger Verstöße bei einem Kriterium, Schritt für Schritt (Peter, 15.11.2026): Eine weiche Grenze
/// (<see cref="Inseloptimierer.WeicheGrenzenSetzen"/>) sinkt um einen Anteil (Standard 5 %, mindestens 1), sobald der beste Plan sie
/// erreicht. Gelingt ein Schritt in der erlaubten Zeit nicht, liegt dort die Grenze dessen, was ohne Nachteil für A und B geht:
/// Die Grenze geht auf den letzten erreichten Wert zurück, und der Lauf rechnet damit weiter.
/// </summary>
public sealed class Herausforderung
{
    private static readonly TimeSpan Abstand = TimeSpan.FromSeconds(2);

    private readonly Staffel staffel;
    private readonly Berechnungsoptionen optionen;
    private readonly double schritt;
    private readonly TimeSpan schrittzeit;
    private readonly TimeSpan vorlauf;
    private readonly List<int> erreicht = [];
    private readonly IReadOnlyDictionary<Kostenkriterium, int> weitere;
    private int? grenze;
    private TimeSpan seit;
    private TimeSpan zuletzt;

    /// <summary>Initialisiert die Herausforderung.</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="kriterium">Das Kriterium (mit Anzahl).</param>
    /// <param name="schritt">Anteil je Schritt (z. B. 0,05).</param>
    /// <param name="schrittzeit">So lange darf ein Schritt dauern.</param>
    /// <param name="vorlauf">So lange rechnet der Automodus zuerst ohne Grenze (Grundlauf, A und B, Glätten).</param>
    /// <param name="weitere">Weiche Grenzen anderer Kriterien, die dabei bleiben (aus früheren Schritten), oder <c>null</c>.</param>
    public Herausforderung(Staffel staffel, Berechnungsoptionen optionen, Kostenkriterium kriterium, double schritt, TimeSpan schrittzeit, TimeSpan vorlauf, IReadOnlyDictionary<Kostenkriterium, int>? weitere = null)
    {
        this.weitere = weitere ?? new Dictionary<Kostenkriterium, int>();
        this.staffel = staffel ?? throw new ArgumentNullException(nameof(staffel));
        this.optionen = optionen ?? throw new ArgumentNullException(nameof(optionen));
        Kriterium = kriterium;
        this.schritt = schritt is > 0 and < 1 ? schritt : 0.05;
        this.schrittzeit = schrittzeit;
        this.vorlauf = vorlauf;
    }

    /// <summary>Holt das Kriterium.</summary>
    public Kostenkriterium Kriterium { get; }

    /// <summary>Holt die Verstöße des besten Plans zu Beginn, oder <c>null</c> vor dem Beginn.</summary>
    public int? Startwert { get; private set; }

    /// <summary>Holt die zuletzt erreichte Grenze, oder <c>null</c>.</summary>
    public int? Erreicht => erreicht.Count > 0 ? erreicht[^1] : null;

    /// <summary>Holt die Grenze, die nicht mehr gelang, oder <c>null</c>.</summary>
    public int? NichtErreicht { get; private set; }

    /// <summary>Holt einen Wert, der angibt, ob die Grenze gefunden ist (oder 0 erreicht).</summary>
    public bool Fertig { get; private set; }

    /// <summary>Die Schritte, z. B. „114 → 108 → 100 (nicht mehr)“.</summary>
    /// <returns>Der Text, leer vor dem Beginn.</returns>
    public string Schritte()
    {
        if (Startwert is not int start || (erreicht.Count == 0 && NichtErreicht is null))
        {
            return string.Empty;
        }

        IEnumerable<int> kette = erreicht.Prepend(start);
        string text = string.Join(" → ", kette.Select(z => z.ToString(CultureInfo.InvariantCulture)));
        return NichtErreicht is int n ? string.Create(CultureInfo.InvariantCulture, $"{text} → {n} (nicht mehr)") : text;
    }

    /// <summary>Prüft den besten Plan und senkt die Grenze, wenn er sie erreicht.</summary>
    /// <param name="optimierer">Der Optimierer.</param>
    /// <param name="jetzt">Zeit seit dem Start des Laufs.</param>
    /// <returns>Eine Meldung, wenn sich etwas geändert hat (Beginn, Schritt erreicht oder nicht), sonst <c>null</c>.</returns>
    public string? Pruefen(Inseloptimierer optimierer, TimeSpan jetzt)
    {
        ArgumentNullException.ThrowIfNull(optimierer);
        if (Fertig || jetzt < vorlauf || jetzt - zuletzt < Abstand)
        {
            return null;
        }

        zuletzt = jetzt;
        int anzahl = Anzahl(optimierer.BesterStand().Spiele);
        string meldung;
        if (grenze is int g && anzahl > g)
        {
            if (jetzt - seit < schrittzeit)
            {
                return null;
            }

            NichtErreicht = g;
            Fertig = true;
            optimierer.WeicheGrenzenSetzen(Grenzen(Erreicht));
            return string.Create(CultureInfo.InvariantCulture, $"Herausforderung: {Kriterium} <= {g} nicht erreicht ({anzahl}) nach {(jetzt - seit).TotalSeconds:0} s; Ende bei {jetzt.TotalSeconds:0} s");
        }

        if (grenze is int g2)
        {
            erreicht.Add(g2);
            meldung = string.Create(CultureInfo.InvariantCulture, $"Herausforderung: {Kriterium} <= {g2} erreicht ({anzahl}) nach {(jetzt - seit).TotalSeconds:0} s, bei {jetzt.TotalSeconds:0} s");
        }
        else
        {
            Startwert = anzahl;
            meldung = string.Create(CultureInfo.InvariantCulture, $"Herausforderung: {Kriterium} beginnt bei {anzahl}, bei {jetzt.TotalSeconds:0} s");
        }

        if (anzahl == 0)
        {
            Fertig = true;
            return meldung + "; 0 erreicht, Ende";
        }

        int neu = Math.Max(0, Math.Min(anzahl - 1, (int)Math.Floor(anzahl * (1 - schritt))));
        grenze = neu;
        seit = jetzt;
        optimierer.WeicheGrenzenSetzen(Grenzen(neu));
        return meldung;
    }

    /// <summary>Die weichen Grenzen: die weiteren, dazu die des Kriteriums (wenn eine).</summary>
    private Dictionary<Kostenkriterium, int> Grenzen(int? eigene)
    {
        var grenzen = new Dictionary<Kostenkriterium, int>(weitere);
        if (eigene is int g)
        {
            grenzen[Kriterium] = g;
        }
        else
        {
            grenzen.Remove(Kriterium);
        }

        return grenzen;
    }

    private int Anzahl(IReadOnlyList<Spiel> plan)
    {
        Planbewertung bewertung = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, optionen);
        (double[] anzahl, _) = Stufeneinteilung.Anzahlen(bewertung);
        return (int)Math.Round(anzahl[(int)Kriterium]);
    }
}
