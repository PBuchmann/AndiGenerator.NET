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
/// einen Wert oder den Namen einer Zeile zeigt das Diagramm des Kriteriums für jeden Plan untereinander, der angeklickte zuerst und
/// hervorgehoben. Seit dem 26.12.2026 geht das bei jeder Zahl: Ohne eigenes Diagramm steht da, wen es trifft und wann
/// (<see cref="Verstossaufstellung"/>), bei Pflicht und Wünschen insgesamt dazu die Saison mit genau diesen Verstößen.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    private readonly Dictionary<Schwerpunkt, (IReadOnlyList<Spiel> Plan, IReadOnlyList<Kostenkriterium> Kriterien, Plandiagramm Bild)> diagrammSpeicher = [];
    private IReadOnlyList<Kostenkriterium> diagrammKriterien = [];
    private string diagrammZeile = string.Empty;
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
        diagrammKriterien = [];
        diagrammPlan = null;
        DiagrammeBilden();
    });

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
        (IReadOnlyList<Kostenkriterium> kriterien, string zeile, Schwerpunkt? plan) = geklickt switch
        {
            Planvergleichswert { HatDiagramm: true } w => (w.Kriterien, w.Zeile, w.Schwerpunkt),
            Planvergleichszeile { HatDiagramm: true } z => (z.Kriterien, z.Name, (Schwerpunkt?)null),
            _ => ([], string.Empty, null),
        };
        if (kriterien.Count == 0)
        {
            return;
        }

        diagrammSpeicher.Clear();
        diagrammKriterien = kriterien;
        diagrammZeile = zeile;
        diagrammPlan = plan;
        DiagrammeBilden();
    }

    /// <summary>Baut den Vergleich aus dem letzten Stand (beim Rechnen bei jedem Takt; neu nur für Pläne, die sich geändert haben).</summary>
    private void DiagrammeBilden()
    {
        if (diagrammKriterien.Count == 0 || wahlstand is not { } st || wahlSitzung is not { } s)
        {
            Vergleichsdiagramme = [];
            Vergleichsteile = [];
            diagrammSpeicher.Clear();
            return;
        }

        // Steckt in einer Summe überall nur ein Kriterium (oft bei der Pflicht), zeigt der Klick gleich dieses.
        Plankachel[] mitPlan = [.. Kacheln.Where(x => x.HatPlan).OrderByDescending(x => x.Schwerpunkt == diagrammPlan)];
        Kostenkriterium[] vorhanden = [.. diagrammKriterien.Where(k => mitPlan.Any(p => Lauf(p).Merkmale?.Anzahl.GetValueOrDefault(k) > 0))];
        IReadOnlyList<Kostenkriterium> kriterien = vorhanden.Length == 1 ? vorhanden : diagrammKriterien;
        Diagrammteil? teil = kriterien.Count == 1 ? Kriteriumserklaerung.Diagramm(kriterien[0]) : null;
        var liste = new List<Plandiagramm>();
        foreach (Plankachel kachel in mitPlan)
        {
            Schwerpunktlauf l = Lauf(kachel);
            if (!wahlbewertungen.TryGetValue(kachel.Schwerpunkt, out var bewertet) || !ReferenceEquals(bewertet.Plan, l.Plan))
            {
                continue;
            }

            if (!diagrammSpeicher.TryGetValue(kachel.Schwerpunkt, out var alt) || !ReferenceEquals(alt.Plan, l.Plan) || !alt.Kriterien.SequenceEqual(kriterien))
            {
                int anzahl = kriterien.Sum(k => l.Merkmale?.Anzahl.GetValueOrDefault(k) ?? 0);
                string wert = kriterien.Count == 1 ? $"{Planqualitaet.Name(kriterien[0])}: {anzahl}" : $"{diagrammZeile}: {anzahl}";
                alt = (l.Plan, kriterien, new Plandiagramm(kachel.Name, wert, teil is null ? null : s.Diagramme(l.Plan), kachel.Schwerpunkt == diagrammPlan)
                {
                    Zeilen = teil is null || IstWechsel(kriterien[0]) ? Verstossaufstellung.Bilden(s, l.Plan, bewertet.Bewertung, kriterien) : [],
                    Matrix = kriterien.Count > 1 ? Summenmatrix(s, l.Plan, bewertet.Bewertung, kriterien) : null,
                });
                diagrammSpeicher[kachel.Schwerpunkt] = alt;
            }

            liste.Add(alt.Bild);
        }

        // Nur neu setzen, wenn sich etwas geändert hat – sonst zeichnet die Ansicht alle zwei Sekunden neu.
        Diagrammteil[] teile = teil is { } t ? [t] : [];
        if (!Vergleichsteile.SequenceEqual(teile))
        {
            Vergleichsteile = teile;
        }

        if (!Vergleichsdiagramme.SequenceEqual(liste))
        {
            Vergleichsdiagramme = liste;
        }

        DiagrammTitel = $"{(kriterien.Count == 1 ? Planqualitaet.Name(kriterien[0]) : diagrammZeile)} in den Plänen";
        DiagrammErklaerung = kriterien.Count == 1
            ? $"{Kriteriumserklaerung.Text(kriterien[0])} {Lesehilfe(kriterien[0])}"
            : "Je Mannschaft, woraus sich die Zahl zusammensetzt; darunter die Saison nur mit diesen Verstößen.";

        Schwerpunktlauf Lauf(Plankachel kachel) => st.Laeufe.First(x => x.Schwerpunkt == kachel.Schwerpunkt);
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
