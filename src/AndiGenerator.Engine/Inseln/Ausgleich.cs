// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Referenz;

namespace AndiGenerator.Engine.Inseln;

/// <summary>
/// Ein ausgewogener Plan von allein (Peter, 29.11.2026): Pflicht und Wünsche der Vereine rechnet der Automodus wie eingeteilt
/// (sie werden dabei nie schlechter); im Feinschliff drückt er dann immer das Kriterium, das gerade am schlechtesten dasteht –
/// gemessen an seinen Kosten wie im Original (die Gewichte von Andreas Hofmann machen die Kriterien vergleichbar: ein
/// 3-Tage-Abstand wiegt dort etwa so viel wie zehn fehlende Heim/Auswärts-Wechsel; der Wechsel im Fenster trägt die Kosten des Wechsels H/A) –, ohne dass ein anderes darüber steigt.
/// Gezählt und begrenzt wird in Verstößen; die Kosten je Verstoß schätzt jede Runde aus dem Plan zu Beginn. Gelingt ein Schritt in der erlaubten Zeit nicht,
/// ist dieses Kriterium ausgereizt: Es bleibt höchstens beim erreichten Wert, und es geht mit dem nächstschlechtesten weiter
/// (lexikografisches Minimax). Kein Kriterium wird dabei schlechter als im Plan zu Beginn der Runde (ein Versuch mit 15 %
/// Spielraum brachte in der Verbandsoberliga nichts – die Suche fand dann eher schlechtere Pläne). Was der Klassenleiter verringern will, zählt doppelt (auch ein Wunsch der Vereine, der
/// dann innerhalb der Wünsche gedrückt wird). Technisch sind es weiche Grenzen (<see cref="Inseloptimierer.WeicheGrenzenSetzen"/>),
/// die nach B und vor dem übrigen C zählen. (Ein erster Versuch, auch Wünsche gegen Feinschliff abzuwägen, ließ in der
/// Verbandsoberliga die Sperrtermine von 0 auf 11 steigen – Wünsche bleiben deshalb Wünsche.)
/// </summary>
public sealed class Ausgleich
{
    private static readonly TimeSpan Abstand = TimeSpan.FromSeconds(2);

    private readonly Staffel staffel;
    private readonly Berechnungsoptionen optionen;
    private readonly TimeSpan schrittzeit;
    private readonly TimeSpan vorlauf;
    private readonly bool runden;
    private readonly Lock sperre = new();
    private readonly Dictionary<Kostenkriterium, int> faktor = [];
    private readonly Dictionary<Kostenkriterium, int> start = [];
    private readonly Dictionary<Kostenkriterium, int> fest = [];
    private readonly Dictionary<Kostenkriterium, double> jeVerstoss = [];
    private readonly Dictionary<Kostenkriterium, int> erreichteWerte = [];
    private readonly Dictionary<Kostenkriterium, int> vorgaben = [];
    private Stufeneinteilung einteilung;
    private Dictionary<Kostenkriterium, int> grenzen = [];
    private Dictionary<Kostenkriterium, int> erreicht = [];
    private double stufe;
    private bool begonnen;
    private bool neuBeginnen = true;
    private TimeSpan seit;
    private TimeSpan? zuletzt;
    private Kostenkriterium? aktuell;
    private bool kleinerVersuch;
    private TimeSpan fertigSeit;

    /// <summary>Initialisiert den Ausgleich.</summary>
    /// <param name="staffel">Die Staffel.</param>
    /// <param name="optionen">Die Optionen.</param>
    /// <param name="einteilung">Die Einteilung des Klassenleiters (Pflicht bleibt Pflicht).</param>
    /// <param name="schrittzeit">So lange darf ein Schritt dauern.</param>
    /// <param name="vorlauf">So lange rechnet der Automodus zuerst nach der Einteilung (Pflicht, Wünsche, Glätten).</param>
    /// <param name="runden">
    /// Ob nach dem Ende eine neue Runde beginnt (beim Rechnen: der Plan wird weiter besser, was ausgereizt schien, geht oft doch
    /// noch); sonst bleibt der Ausgleich fertig.
    /// </param>
    public Ausgleich(Staffel staffel, Berechnungsoptionen optionen, Stufeneinteilung einteilung, TimeSpan schrittzeit, TimeSpan vorlauf, bool runden = false)
    {
        this.runden = runden;
        this.staffel = staffel ?? throw new ArgumentNullException(nameof(staffel));
        this.optionen = optionen ?? throw new ArgumentNullException(nameof(optionen));
        ArgumentNullException.ThrowIfNull(einteilung);
        this.einteilung = einteilung.Vervollstaendigt();
        this.schrittzeit = schrittzeit;
        this.vorlauf = vorlauf;
    }

    /// <summary>Holt einen Wert, der angibt, ob nichts mehr geht (alle Kriterien ausgereizt oder ohne Verstöße).</summary>
    public bool Fertig { get; private set; }

    /// <summary>Holt den Stand für die Anzeige.</summary>
    /// <returns>Der Stand.</returns>
    public Ausgleichsstand Stand()
    {
        lock (sperre)
        {
            return new Ausgleichsstand(begonnen, Fertig, aktuell, aktuell is Kostenkriterium k ? grenzen.GetValueOrDefault(k) : null, [.. fest.Keys], [.. faktor.Keys]);
        }
    }

    /// <summary>Übernimmt eine geänderte Einteilung des Klassenleiters; der Ausgleich beginnt beim besten Plan neu.</summary>
    /// <param name="neu">Die neue Einteilung.</param>
    public void EinteilungAendern(Stufeneinteilung neu)
    {
        ArgumentNullException.ThrowIfNull(neu);
        lock (sperre)
        {
            einteilung = neu.Vervollstaendigt();
            Neu();
        }
    }

    /// <summary>
    /// Ein Kriterium ist dem Klassenleiter wichtiger („verringern“): Es zählt ab jetzt doppelt so viel (jedes weitere Mal noch
    /// einmal doppelt), der Ausgleich beginnt beim besten Plan neu und drückt es so zuerst.
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    public void Bevorzugen(Kostenkriterium k)
    {
        lock (sperre)
        {
            faktor[k] = faktor.GetValueOrDefault(k, 1) * 2;
            Neu();
        }
    }

    /// <summary>
    /// Feste weiche Grenzen, die immer gelten (Peter, 18.12.2026: in den Plänen zur Wahl werden 3-Tage-Abstand und 2 Spiele pro
    /// Woche je Plan unterschiedlich stark gedrückt – „nur wenn gratis“ ist eine weiche Grenze 0). Der Ausgleich drückt diese
    /// Kriterien nicht selbst, gibt die Grenzen aber mit seinen eigenen weiter, statt sie zu überschreiben.
    /// </summary>
    /// <param name="grenzen">Je Kriterium die Grenze.</param>
    public void Vorgeben(IReadOnlyDictionary<Kostenkriterium, int> grenzen)
    {
        ArgumentNullException.ThrowIfNull(grenzen);
        lock (sperre)
        {
            foreach ((Kostenkriterium k, int g) in grenzen)
            {
                vorgaben[k] = Math.Max(0, g);
            }
        }
    }

    /// <summary>Prüft den besten Plan und senkt die Grenzen, wenn er sie erreicht (auf dem Faden des Laufs).</summary>
    /// <param name="optimierer">Der Optimierer.</param>
    /// <param name="jetzt">Zeit seit dem Start des Laufs.</param>
    /// <returns>Eine Meldung, wenn sich etwas geändert hat, sonst <c>null</c>.</returns>
    public string? Pruefen(Inseloptimierer optimierer, TimeSpan jetzt)
    {
        ArgumentNullException.ThrowIfNull(optimierer);
        if (jetzt < vorlauf || (zuletzt is TimeSpan z && jetzt - z < Abstand))
        {
            return null;
        }

        lock (sperre)
        {
            if (Fertig && !neuBeginnen && !(runden && jetzt - fertigSeit >= schrittzeit))
            {
                return null;
            }
        }

        zuletzt = jetzt;
        IReadOnlyList<Spiel> plan = optimierer.BesterStand().Spiele;
        if (plan.Count == 0)
        {
            return null;
        }

        (Dictionary<Kostenkriterium, int> anzahl, Dictionary<Kostenkriterium, double> kosten) = Zaehlen(plan);
        (Dictionary<Kostenkriterium, int>? neu, string? meldung) = Schritt(anzahl, jetzt, kosten);
        if (neu is not null)
        {
            optimierer.WeicheGrenzenSetzen(neu, vorgaben.Keys);
        }

        return meldung;
    }

    /// <summary>
    /// Ein Schritt des Ausgleichs (ohne Optimierer, zum Testen): beginnt, senkt die Grenzen oder hält ein ausgereiztes Kriterium
    /// fest.
    /// </summary>
    /// <param name="werte">Die Verstöße des besten Plans je Kriterium.</param>
    /// <param name="jetzt">Zeit seit dem Start des Laufs.</param>
    /// <param name="kosten">Die Kosten je Kriterium (wie im Original), oder <c>null</c>: dann zählt jeder Verstoß gleich.</param>
    /// <returns>Die neuen weichen Grenzen (oder <c>null</c>, wenn sie bleiben) und eine Meldung.</returns>
    public (Dictionary<Kostenkriterium, int>? Grenzen, string? Meldung) Schritt(IReadOnlyDictionary<Kostenkriterium, int> werte, TimeSpan jetzt, IReadOnlyDictionary<Kostenkriterium, double>? kosten = null)
    {
        ArgumentNullException.ThrowIfNull(werte);
        lock (sperre)
        {
            if (neuBeginnen)
            {
                Beginnen(werte, kosten);
                return Senken(werte, jetzt, string.Create(CultureInfo.InvariantCulture, $"Ausgleich beginnt bei {jetzt.TotalSeconds:0} s"));
            }

            if (Fertig)
            {
                if (!runden || jetzt - fertigSeit < schrittzeit)
                {
                    return (null, null);
                }

                // Neue Runde vom jetzt besten Plan aus.
                Beginnen(werte, kosten);
                return Senken(werte, jetzt, string.Create(CultureInfo.InvariantCulture, $"Ausgleich: neue Runde bei {jetzt.TotalSeconds:0} s"));
            }

            if (Kandidaten().All(k => werte.GetValueOrDefault(k) <= grenzen.GetValueOrDefault(k, int.MaxValue)))
            {
                // Ausgereizte, die von selbst besser geworden sind, bleiben beim besseren Wert.
                foreach (Kostenkriterium k in fest.Keys.ToList())
                {
                    fest[k] = Math.Min(fest[k], werte.GetValueOrDefault(k));
                }

                erreicht = Grenzen(stufe);
                foreach (Kostenkriterium k in Kandidaten())
                {
                    erreichteWerte[k] = werte.GetValueOrDefault(k);
                }

                return Senken(werte, jetzt, null);
            }

            if (jetzt - seit < schrittzeit)
            {
                return (null, null);
            }

            // Zu großer Schritt? Dann noch einmal mit einem Verstoß weniger beim schlechtesten.
            if (!kleinerVersuch && aktuell is Kostenkriterium k0 && erreichteWerte.TryGetValue(k0, out int e0) && grenzen.GetValueOrDefault(k0) < e0 - 1)
            {
                kleinerVersuch = true;
                stufe = Hoehe(k0, e0 - 1);
                grenzen = Grenzen(stufe);
                seit = jetzt;
                return (grenzen, string.Create(CultureInfo.InvariantCulture, $"Ausgleich: kleinerer Schritt, {k0} höchstens {grenzen[k0]}"));
            }

            // Ausgereizt: Was die Grenze nicht erreicht hat, bleibt beim zuletzt erreichten Wert.
            List<Kostenkriterium> ueber = [.. Kandidaten().Where(k => !fest.ContainsKey(k) && werte.GetValueOrDefault(k) > grenzen.GetValueOrDefault(k, int.MaxValue))];
            foreach (Kostenkriterium k in ueber)
            {
                fest[k] = erreicht.GetValueOrDefault(k, start.GetValueOrDefault(k));
            }

            return Senken(werte, jetzt, "Ausgleich: ausgereizt " + string.Join(", ", ueber));
        }
    }

    private static bool Spieltagskriterium(Kostenkriterium k) => k is Kostenkriterium.Spieltaglaenge or Kostenkriterium.Spieltagueberlappung
        or Kostenkriterium.LetzterSpieltagLaenge or Kostenkriterium.LetzterSpieltagUeberlappung;

    /// <summary>Die Kosten je Verstoß (ohne Kosten: jeder Verstoß 1; ohne Verstöße: unbekannt, 0).</summary>
    private static double JeVerstoss(int anzahl, double? kosten)
    {
        if (kosten is not double summe)
        {
            return 1;
        }

        return anzahl > 0 ? Math.Max(0, summe) / anzahl : 0;
    }

    private void Neu()
    {
        neuBeginnen = true;
        Fertig = false;
    }

    private void Beginnen(IReadOnlyDictionary<Kostenkriterium, int> werte, IReadOnlyDictionary<Kostenkriterium, double>? kosten)
    {
        begonnen = true;
        neuBeginnen = false;
        Fertig = false;
        fest.Clear();
        start.Clear();
        erreichteWerte.Clear();
        jeVerstoss.Clear();
        foreach (Kostenkriterium k in Kandidaten())
        {
            int n = werte.GetValueOrDefault(k);
            start[k] = n;
            erreichteWerte[k] = n;
            jeVerstoss[k] = JeVerstoss(n, kosten?.GetValueOrDefault(k));
        }

        stufe = Kandidaten().Select(k => Hoehe(k, werte.GetValueOrDefault(k))).DefaultIfEmpty(0).Max();
        grenzen = Grenzen(stufe);
        erreicht = new Dictionary<Kostenkriterium, int>(grenzen);
    }

    /// <summary>Senkt die Stufe so, dass das schlechteste nicht ausgereizte Kriterium mindestens einen Verstoß weniger haben muss.</summary>
    private (Dictionary<Kostenkriterium, int>? Grenzen, string? Meldung) Senken(IReadOnlyDictionary<Kostenkriterium, int> werte, TimeSpan jetzt, string? meldung)
    {
        List<Kostenkriterium> offen = [.. Kandidaten().Where(k => !fest.ContainsKey(k) && werte.GetValueOrDefault(k) > 0)];
        kleinerVersuch = false;
        if (offen.Count == 0)
        {
            Fertig = true;
            fertigSeit = jetzt;
            aktuell = null;
            grenzen = Grenzen(stufe);
            return (grenzen, (meldung is null ? string.Empty : meldung + "; ") + "Ausgleich fertig");
        }

        Kostenkriterium schlechtestes = offen.MaxBy(k => Hoehe(k, werte[k]));
        double ziel = Math.Min(stufe * 0.9, Hoehe(schlechtestes, werte[schlechtestes] - 1));
        stufe = Math.Max(0, ziel);
        aktuell = schlechtestes;
        grenzen = Grenzen(stufe);
        seit = jetzt;
        string schritt = string.Create(CultureInfo.InvariantCulture, $"Ausgleich: {schlechtestes} {werte[schlechtestes]} -> höchstens {grenzen[schlechtestes]} (Stufe {stufe:0.00})");
        return (grenzen, meldung is null ? schritt : meldung + "; " + schritt);
    }

    /// <summary>Die weichen Grenzen zur Stufe: ausgereizte fest, die übrigen höchstens auf der Stufe und nie schlechter als zu Beginn.</summary>
    private Dictionary<Kostenkriterium, int> Grenzen(double s)
    {
        var ergebnis = new Dictionary<Kostenkriterium, int>();
        foreach (Kostenkriterium k in Kandidaten())
        {
            if (fest.TryGetValue(k, out int g))
            {
                ergebnis[k] = g;
                continue;
            }

            int anfang = start.GetValueOrDefault(k);
            int hoechstens = anfang;
            double einheit = jeVerstoss.GetValueOrDefault(k) * Gewicht(k);
            int aufStufe = einheit > 0 ? (int)Math.Floor((s / einheit) + 1e-9) : hoechstens;
            ergebnis[k] = Math.Max(0, Math.Min(hoechstens, aufStufe));
        }

        foreach ((Kostenkriterium k, int g) in vorgaben)
        {
            ergebnis[k] = ergebnis.TryGetValue(k, out int eigene) ? Math.Min(eigene, g) : g;
        }

        return ergebnis;
    }

    /// <summary>Wie schlecht ein Kriterium dasteht: geschätzte Kosten (mal Faktor, wenn es verringert werden soll).</summary>
    private double Hoehe(Kostenkriterium k, int anzahl) => Math.Max(0, anzahl) * jeVerstoss.GetValueOrDefault(k) * Gewicht(k);

    private int Gewicht(Kostenkriterium k) => faktor.GetValueOrDefault(k, 1);

    /// <summary>
    /// Der Feinschliff, dazu Wünsche, die verringert werden sollen (Pflicht nie). Die Spieltage nicht: Ihre Anzahl ist meist
    /// durch die Meldungen festgelegt (in allen Plänen der Verbandsoberliga gleich), nur ihre Kosten ändern sich.
    /// </summary>
    private IEnumerable<Kostenkriterium> Kandidaten() =>
        einteilung.C.Concat(einteilung.B.Where(faktor.ContainsKey)).Where(k => Stufeneinteilung.HatAnzahl(k) && !Spieltagskriterium(k) && !vorgaben.ContainsKey(k));

    private (Dictionary<Kostenkriterium, int> Anzahl, Dictionary<Kostenkriterium, double> Kosten) Zaehlen(IReadOnlyList<Spiel> plan)
    {
        Planbewertung bewertung = Referenzbewertung.Bewerten(staffel with { BestehenderSpielplan = plan }, optionen);
        (double[] anzahl, double[] kosten) = Stufeneinteilung.Anzahlen(bewertung);
        Kostenkriterium[] alle = [.. Enum.GetValues<Kostenkriterium>().Where(Stufeneinteilung.HatAnzahl)];
        return (alle.ToDictionary(k => k, k => (int)Math.Round(anzahl[(int)k])), alle.ToDictionary(k => k, k => kosten[(int)k]));
    }
}
