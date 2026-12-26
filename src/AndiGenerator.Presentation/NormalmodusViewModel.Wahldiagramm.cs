// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Rendering;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Der Klick auf eine Zahl der Vergleichstabelle „Pläne zur Wahl“ (Peter, 17.12. und 26.12.2026): In einem eigenen Fenster steht, wen
/// das Kriterium in diesem einen Plan trifft und wann – als Diagramm, wo es eins gibt, sonst als Aufstellung
/// (<see cref="Verstossaufstellung"/>), bei Pflicht und Wünschen insgesamt dazu die Saison mit genau diesen Verstößen.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    private IReadOnlyList<Kostenkriterium> diagrammKriterien = [];
    private string diagrammZeile = string.Empty;
    private Schwerpunkt diagrammPlan;
    private IReadOnlyList<Spiel>? diagrammStand;
    private Plandiagramm? planbild;
    private string diagrammTitel = string.Empty;
    private string diagrammErklaerung = string.Empty;
    private IRelayCommand<object?>? diagrammCommand;
    private IRelayCommand? diagrammSchliessenCommand;

    /// <summary>Holt das Bild zur angeklickten Zahl, oder <c>null</c>, solange keine gewählt ist.</summary>
    public Plandiagramm? Planbild
    {
        get => planbild;
        private set
        {
            if (SetProperty(ref planbild, value))
            {
                OnPropertyChanged(nameof(HatPlanbild));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob das Fenster zur angeklickten Zahl offen sein soll.</summary>
    public bool HatPlanbild => Planbild is not null;

    /// <summary>Holt die Überschrift, z. B. „Auswärtskoppel: 1“.</summary>
    public string DiagrammTitel
    {
        get => diagrammTitel;
        private set => SetProperty(ref diagrammTitel, value);
    }

    /// <summary>Holt, was das Kriterium bedeutet.</summary>
    public string DiagrammErklaerung
    {
        get => diagrammErklaerung;
        private set => SetProperty(ref diagrammErklaerung, value);
    }

    /// <summary>Holt den Befehl für einen Klick auf eine Zahl (<see cref="Planvergleichswert"/>).</summary>
    public IRelayCommand<object?> DiagrammCommand => diagrammCommand ??= new RelayCommand<object?>(DiagrammZeigen);

    /// <summary>Holt den Befehl, der die Zahl wieder abwählt (das Fenster schließt sich).</summary>
    public IRelayCommand DiagrammSchliessenCommand => diagrammSchliessenCommand ??= new RelayCommand(DiagrammSchliessen);

    private static string Lesehilfe(Kostenkriterium k) => k switch
    {
        Kostenkriterium.Heimkoppel or Kostenkriterium.HeimkoppelWennMoeglich =>
            "Je Mannschaft alle gewünschten Tage: grün mit zwei Heimspielen, orange ohne. Mehr Koppeln, als Heimspiele da sind, zählen nicht als Verstoß.",
        Kostenkriterium.Auswaertskoppel =>
            "Je Mannschaft alle gewünschten Paare von Gastgebern: grün zusammengelegt, orange nicht. Reicht für einen Gastgeber eins von mehreren Paaren, zählt das andere nicht als Verstoß.",
        _ when IstWechsel(k) =>
            "Oben die Verstöße je Mannschaft, wie sie in der Tabelle zählen. Darunter je Mannschaft alle Spiele der Reihe nach; die „Brüche“ daneben sind einfache Wiederholungen, die Tabelle zählt je nach Regel anders.",
        _ when Kriteriumserklaerung.Diagramm(k) is not null => Kriteriumserklaerung.Lesehilfe(k),
        _ => "Je Mannschaft die betroffenen Tage (an einem Tag kann mehr als einer zählen); mit der Maus darüber steht, was dort nicht stimmt.",
    };

    /// <summary>Beim Wechsel zählt die Tabelle (je nach Regel im Fenster) anders als das Diagramm, deshalb stehen dort beide.</summary>
    private static bool IstWechsel(Kostenkriterium k) => k is Kostenkriterium.WechselFenster or Kostenkriterium.WechselSerie;

    private static List<Fundstelle> NurDiese(IReadOnlyList<Fundstelle> alle, Planbewertung bewertung, IReadOnlyList<Kostenkriterium> kriterien) =>
    [
        .. bewertung.Mannschaften.SelectMany((m, t) => kriterien.SelectMany(k => Verstossaufstellung.Funde(alle, m.Name, k, bewertung.Zusatz?.VieleSperrtermine is { } v && v[t]))),
    ];

    private void DiagrammZeigen(object? geklickt)
    {
        if (geklickt is not Planvergleichswert { HatDiagramm: true } wert || wert.Kriterien.Count == 0)
        {
            return;
        }

        diagrammKriterien = wert.Kriterien;
        diagrammZeile = wert.Zeile;
        diagrammPlan = wert.Schwerpunkt;
        diagrammStand = null;
        DiagrammBilden();
    }

    private void DiagrammSchliessen()
    {
        diagrammKriterien = [];
        diagrammStand = null;
        Planbild = null;
    }

    /// <summary>
    /// Baut das Bild aus dem letzten Stand (beim Rechnen bei jedem Takt, neu nur bei einem neuen Plan). Fällt der Plan aus der Tabelle,
    /// bleibt das letzte Bild stehen, bis man das Fenster schließt.
    /// </summary>
    private void DiagrammBilden()
    {
        if (diagrammKriterien.Count == 0
            || wahlstand is not { } st
            || wahlSitzung is not { } s
            || st.Laeufe.FirstOrDefault(x => x.Schwerpunkt == diagrammPlan) is not { Merkmale: { } merkmale } lauf
            || ReferenceEquals(diagrammStand, lauf.Plan)
            || !wahlbewertungen.TryGetValue(diagrammPlan, out var bewertet)
            || !ReferenceEquals(bewertet.Plan, lauf.Plan))
        {
            return;
        }

        // Steckt in einer Summe nur ein Kriterium (oft bei der Pflicht), zeigt der Klick gleich dieses.
        Kostenkriterium[] vorhanden = [.. diagrammKriterien.Where(k => merkmale.Anzahl.GetValueOrDefault(k) > 0)];
        IReadOnlyList<Kostenkriterium> kriterien = vorhanden.Length == 1 ? vorhanden : diagrammKriterien;
        int anzahl = kriterien.Sum(k => merkmale.Anzahl.GetValueOrDefault(k));
        Kostenkriterium? einzeln = kriterien.Count == 1 ? kriterien[0] : null;
        Diagrammteil? teil = einzeln is { } e ? Kriteriumserklaerung.Diagramm(e) : null;
        diagrammStand = lauf.Plan;
        DiagrammTitel = string.Create(CultureInfo.GetCultureInfo("de-DE"), $"{(einzeln is { } k && diagrammKriterien.Count > 1 ? Planqualitaet.Name(k) : diagrammZeile)}: {anzahl}");
        DiagrammErklaerung = einzeln is { } n
            ? $"{Kriteriumserklaerung.Text(n)} {Lesehilfe(n)}"
            : "Je Mannschaft, woraus sich die Zahl zusammensetzt; darunter die Saison nur mit diesen Verstößen.";
        Planbild = new Plandiagramm(Schwerpunkte.Name(diagrammPlan), teil is null ? null : s.Diagramme(lauf.Plan), teil is { } t ? [t] : [])
        {
            Zeilen = teil is null || IstWechsel(kriterien[0]) ? Verstossaufstellung.Bilden(s, lauf.Plan, bewertet.Bewertung, kriterien) : [],
            Matrix = einzeln is null && anzahl > 0 ? Summenmatrix(s, lauf.Plan, bewertet.Bewertung, kriterien) : null,
        };
    }

    /// <summary>Die Saison eines Plans nur mit den Verstößen dieser Kriterien.</summary>
    private Saisonmatrix Summenmatrix(Plansitzung s, IReadOnlyList<Spiel> plan, Planbewertung bewertung, IReadOnlyList<Kostenkriterium> kriterien) => Saisonmatrixbau.Bauen(
        plan,
        [.. bewertung.Mannschaften.Select(m => m.Name)],
        NurDiese(s.Fundstellen(plan), bewertung, kriterien),
        kriterien.Contains(Kostenkriterium.Spielverteilung) ? bewertung.Zusatz?.Pausen : null,
        hauptfenster.Einteilung,
        Zaehlen(bewertung),
        new HashSet<Kostenkriterium>(Enum.GetValues<Kostenkriterium>().Except(kriterien)),
        null,
        vieleSperrtermine: bewertung.Zusatz?.VieleSperrtermine,
        optionen: s.Optionen);
}
