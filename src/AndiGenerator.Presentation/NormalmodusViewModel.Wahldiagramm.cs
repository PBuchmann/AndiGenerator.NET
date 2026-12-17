// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Rendering;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Der Diagrammvergleich unter der Tabelle „Pläne zur Wahl“ (Peter, 17.12.2026: „Man soll mit Klick auf die einzelnen Einträge in
/// der Tabelle zu den jeweiligen Diagrammen kommen können, um die Güte des Terminplans direkt vergleichen zu können“): Ein Klick auf
/// einen Wert oder den Namen einer Zeile zeigt das Diagramm des Kriteriums für jeden Plan untereinander, der angeklickte hervorgehoben.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    private readonly Dictionary<Schwerpunkt, (IReadOnlyList<Spiel> Plan, Diagrammdaten Daten)> diagrammSpeicher = [];
    private Kostenkriterium? diagrammKriterium;
    private Schwerpunkt? diagrammPlan;
    private IReadOnlyList<Plandiagramm> vergleichsdiagramme = [];
    private IReadOnlyList<Diagrammteil> vergleichsteile = [];
    private string diagrammTitel = string.Empty;
    private string diagrammErklaerung = string.Empty;
    private IRelayCommand<object?>? diagrammCommand;
    private IRelayCommand? diagrammSchliessenCommand;

    /// <summary>Holt je Plan das Diagramm des angeklickten Kriteriums (leer, solange keins gewählt ist).</summary>
    public IReadOnlyList<Plandiagramm> Vergleichsdiagramme
    {
        get => vergleichsdiagramme;
        private set
        {
            if (SetProperty(ref vergleichsdiagramme, value))
            {
                OnPropertyChanged(nameof(HatVergleichsdiagramme));
            }
        }
    }

    /// <summary>Holt den Teil der Diagramme, der zum Kriterium gehört.</summary>
    public IReadOnlyList<Diagrammteil> Vergleichsteile
    {
        get => vergleichsteile;
        private set => SetProperty(ref vergleichsteile, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob der Diagrammvergleich gezeigt wird.</summary>
    public bool HatVergleichsdiagramme => Vergleichsdiagramme.Count > 0;

    /// <summary>Holt die Überschrift des Diagrammvergleichs, z. B. „3-Tage-Abstand in den Plänen“.</summary>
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

    /// <summary>Holt den Befehl für einen Klick auf einen Wert (<see cref="Planvergleichswert"/>) oder eine Zeile (<see cref="Planvergleichszeile"/>).</summary>
    public IRelayCommand<object?> DiagrammCommand => diagrammCommand ??= new RelayCommand<object?>(DiagrammZeigen);

    /// <summary>Holt den Befehl, der den Diagrammvergleich schließt.</summary>
    public IRelayCommand DiagrammSchliessenCommand => diagrammSchliessenCommand ??= new RelayCommand(() =>
    {
        diagrammKriterium = null;
        diagrammPlan = null;
        DiagrammeBilden();
    });

    private void DiagrammZeigen(object? geklickt)
    {
        (Kostenkriterium? k, Schwerpunkt? plan) = geklickt switch
        {
            Planvergleichswert { HatDiagramm: true } w => (w.Kriterium, w.Schwerpunkt),
            Planvergleichszeile { HatDiagramm: true } z => (z.Kriterium, (Schwerpunkt?)null),
            _ => (null, null),
        };
        if (k is null)
        {
            return;
        }

        diagrammKriterium = k;
        diagrammPlan = plan;
        DiagrammeBilden();
    }

    /// <summary>Baut den Diagrammvergleich aus dem letzten Stand (beim Rechnen bei jedem Takt; neu gezählt nur, wenn sich ein Plan geändert hat).</summary>
    private void DiagrammeBilden()
    {
        if (diagrammKriterium is not Kostenkriterium k || Kriteriumserklaerung.Diagramm(k) is not Diagrammteil teil
            || wahlstand is not { } st || wahlSitzung is not { } s)
        {
            Vergleichsdiagramme = [];
            Vergleichsteile = [];
            diagrammSpeicher.Clear();
            return;
        }

        var liste = new List<Plandiagramm>();
        foreach (Plankachel kachel in Kacheln.Where(x => x.HatPlan))
        {
            Schwerpunktlauf l = st.Laeufe.First(x => x.Schwerpunkt == kachel.Schwerpunkt);
            if (!diagrammSpeicher.TryGetValue(kachel.Schwerpunkt, out var alt) || !ReferenceEquals(alt.Plan, l.Plan))
            {
                alt = (l.Plan, s.Diagramme(l.Plan));
                diagrammSpeicher[kachel.Schwerpunkt] = alt;
            }

            int anzahl = l.Merkmale?.Anzahl.GetValueOrDefault(k) ?? 0;
            liste.Add(new Plandiagramm(kachel.Name, $"{Planqualitaet.Name(k)}: {anzahl}", alt.Daten, kachel.Schwerpunkt == diagrammPlan));
        }

        // Nur neu setzen, wenn sich etwas geändert hat – sonst zeichnet die Ansicht alle zwei Sekunden neu.
        if (Vergleichsteile is not [Diagrammteil bisher] || bisher != teil)
        {
            Vergleichsteile = [teil];
        }

        if (!Vergleichsdiagramme.SequenceEqual(liste))
        {
            Vergleichsdiagramme = liste;
        }

        DiagrammTitel = $"{Planqualitaet.Name(k)} in den Plänen";
        DiagrammErklaerung = Kriteriumserklaerung.Text(k);
    }
}
