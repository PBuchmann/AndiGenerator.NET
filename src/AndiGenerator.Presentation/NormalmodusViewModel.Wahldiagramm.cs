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
/// Ein gewähltes Ziel der Seite „Ihr Plan“ (Peter, 01.01.2027, vorher ein eigenes Fenster): Die Ansichten zeigen dann nur noch dieses – die
/// Saison seine Spiele, die Diagramme sein Bild mit den Verstößen je Mannschaft.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    private IReadOnlyList<Kostenkriterium> zielwahl = [];
    private string zielwahlname = string.Empty;
    private Zielfarbe zielwahlfarbe;
    private (IReadOnlyList<Spiel> Plan, IReadOnlyList<Kostenkriterium> Ziel)? diagrammStand;
    private Plandiagramm? planbild;
    private string diagrammTitel = string.Empty;
    private string diagrammErklaerung = string.Empty;
    private IRelayCommand<object?>? zielWaehlenCommand;
    private IRelayCommand? alleZieleCommand;

    /// <summary>Holt das Bild zum gewählten Ziel, oder <c>null</c>, solange keins gewählt ist.</summary>
    public Plandiagramm? Planbild
    {
        get => planbild;
        private set
        {
            if (SetProperty(ref planbild, value))
            {
                OnPropertyChanged(nameof(HatPlanbild));
                AnsichtGeaendert();
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es ein Bild zum gewählten Ziel gibt.</summary>
    public bool HatPlanbild => Planbild is not null;

    /// <summary>Holt einen Wert, der angibt, ob nur ein Ziel zu sehen ist.</summary>
    public bool HatZielwahl => zielwahl.Count > 0;

    /// <summary>Holt den Namen des gewählten Ziels.</summary>
    public string Zielwahlname
    {
        get => zielwahlname;
        private set => SetProperty(ref zielwahlname, value);
    }

    /// <summary>Holt die Farbe des gewählten Ziels.</summary>
    public Zielfarbe Zielwahlfarbe
    {
        get => zielwahlfarbe;
        private set => SetProperty(ref zielwahlfarbe, value);
    }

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

    /// <summary>Holt den Befehl für einen Klick auf ein Ziel (<see cref="IZielauswahl"/>); ein zweiter Klick zeigt wieder alle.</summary>
    public IRelayCommand<object?> ZielWaehlenCommand => zielWaehlenCommand ??= new RelayCommand<object?>(geklickt =>
    {
        if (geklickt is IZielauswahl { Kriterien.Count: > 0 } ziel)
        {
            ZielWaehlen(ziel.Kriterien.ToHashSet().SetEquals(zielwahl) ? null : ziel);
        }
    });

    /// <summary>Holt den Befehl, der wieder alle Ziele zeigt.</summary>
    public IRelayCommand AlleZieleCommand => alleZieleCommand ??= new RelayCommand(() => ZielWaehlen(null));

    private static string Lesehilfe(Kostenkriterium k) => k switch
    {
        Kostenkriterium.Heimkoppel or Kostenkriterium.HeimkoppelWennMoeglich =>
            "Je Mannschaft alle gewünschten Tage: grün mit zwei Heimspielen, sonst ohne. Mehr Koppeln, als Heimspiele da sind, zählen nicht als Verstoß.",
        Kostenkriterium.Auswaertskoppel =>
            "Je Mannschaft alle gewünschten Paare von Gastgebern: grün zusammengelegt, sonst nicht. Reicht für einen Gastgeber eins von mehreren Paaren, zählt das andere nicht als Verstoß.",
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

    private void ZielWaehlen(IZielauswahl? ziel)
    {
        zielwahl = ziel?.Kriterien ?? [];
        Zielwahlname = ziel?.Name ?? string.Empty;
        Zielwahlfarbe = ziel switch
        {
            Laufvergleichsspalte s => s.Farbe,
            Zielzeile z => z.Farbe,
            _ => default,
        };
        OnPropertyChanged(nameof(HatZielwahl));
        if (ziel is null)
        {
            Planbild = null;
            diagrammStand = null;
        }
        else if (Ansicht == Planansicht.Verlauf)
        {
            // Die Kurve zeigt immer alle Ziele.
            Ansicht = Planansicht.Mannschaften;
        }

        ListeNeu();
    }

    /// <summary>Baut das Bild zum gewählten Ziel (beim Rechnen bei jedem Takt, neu nur bei einem anderen Plan oder Ziel).</summary>
    private void DiagrammBilden()
    {
        if (zielwahl.Count == 0
            || wahlSitzung is not { } s
            || gezeigterLauf is not { Lauf: { Merkmale: { } merkmale } lauf } bewertet
            || (diagrammStand is { } alt && ReferenceEquals(alt.Plan, lauf.Plan) && ReferenceEquals(alt.Ziel, zielwahl)))
        {
            return;
        }

        // Steckt in einer Summe nur ein Kriterium (oft bei der Pflicht), zeigt der Klick gleich dieses.
        Kostenkriterium[] vorhanden = [.. zielwahl.Where(k => merkmale.Anzahl.GetValueOrDefault(k) > 0)];
        IReadOnlyList<Kostenkriterium> kriterien = vorhanden.Length == 1 ? vorhanden : zielwahl;
        int anzahl = kriterien.Sum(k => merkmale.Anzahl.GetValueOrDefault(k));
        Kostenkriterium? einzeln = kriterien.Count == 1 ? kriterien[0] : null;
        Diagrammteil? teil = einzeln is { } e ? Kriteriumserklaerung.Diagramm(e) : null;
        diagrammStand = (lauf.Plan, zielwahl);
        DiagrammTitel = string.Create(CultureInfo.GetCultureInfo("de-DE"), $"{(einzeln is { } k && zielwahl.Count > 1 ? Planqualitaet.Name(k) : Zielwahlname)}: {anzahl}");
        DiagrammErklaerung = einzeln is { } n
            ? $"{Kriteriumserklaerung.Text(n)} {Lesehilfe(n)}"
            : "Je Mannschaft, woraus sich die Zahl zusammensetzt; darunter die Saison nur mit diesen Verstößen.";
        Planbild = new Plandiagramm(Planname(lauf.Schwerpunkt), teil is null ? null : s.Diagramme(lauf.Plan), teil is { } t ? [t] : [])
        {
            Zeilen = teil is null || IstWechsel(kriterien[0]) ? Verstossaufstellung.Bilden(s, lauf.Plan, bewertet.Bewertung, kriterien, k2 => zielfarben.TryGetValue(k2, out Zielfarbe f) ? f : new Zielfarbe(Zielart.Feinschliff, 0)) : [],
            Kriterium = einzeln,
            Farben = zielfarben,
            Matrix = einzeln is null && anzahl > 0 ? Saisonbild(s, lauf.Plan, bewertet.Bewertung, kriterien) : null,
        };
    }

    /// <summary>Die Saison eines Plans mit den Verstößen dieser Kriterien.</summary>
    /// <param name="s">Die Sitzung.</param>
    /// <param name="plan">Der Plan.</param>
    /// <param name="bewertung">Seine Bewertung.</param>
    /// <param name="nur">Die Kriterien, oder leer für alle.</param>
    private Saisonmatrix Saisonbild(Plansitzung s, IReadOnlyList<Spiel> plan, Planbewertung bewertung, IReadOnlyList<Kostenkriterium> nur)
    {
        IReadOnlyList<Fundstelle> stellen = [.. s.Fundstellen(plan), .. Serienfunde.Bilden(plan, bewertung)];
        return Saisonmatrixbau.Bauen(
            plan,
            [.. bewertung.Mannschaften.Select(m => m.Name)],
            nur.Count == 0 ? stellen : NurDiese(stellen, bewertung, nur),
            nur.Count == 0 || nur.Contains(Kostenkriterium.Spielverteilung) ? bewertung.Zusatz?.Pausen : null,
            hauptfenster.Einteilung,
            Zaehlen(bewertung),
            nur.Count == 0 ? new HashSet<Kostenkriterium>() : new HashSet<Kostenkriterium>(Enum.GetValues<Kostenkriterium>().Except(nur)),
            null,
            vieleSperrtermine: bewertung.Zusatz?.VieleSperrtermine,
            optionen: s.Optionen);
    }
}
