// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Tachos und Saisonmatrix (Peter, 28.11.2026): Die Tachos sagen, wie gut der Plan ist, die Matrix zeigt, wo genau – jede
/// Mannschaft über die Saison, jeder Verstoß an seinen Spielen. Beim Rechnen wächst sie mit dem besten Plan mit (gelöste
/// Verstöße blitzen grün auf), in der Bewertung zeigt sie den fertigen Plan. Schalter blenden Arten ein und aus, „Nur …
/// zeigen“ ein Gewicht.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    private readonly HashSet<Kostenkriterium> ausgeblendet = [];
    private IReadOnlyList<Spiel>? saisonPlan;
    private IReadOnlyList<Fundstelle> saisonFundstellen = [];
    private IReadOnlyList<IReadOnlyList<(double Start, double Ende)>>? saisonPausen;
    private IReadOnlyList<bool>? saisonViele;
    private IReadOnlyDictionary<Kostenkriterium, int> saisonAnzahlen = new Dictionary<Kostenkriterium, int>();
    private IReadOnlyList<string> saisonNamen = [];
    private int saisonHarte;
    private Saisonmatrix? saison;
    private IReadOnlyList<Saisongruppe> saisongruppen = [];
    private IReadOnlyList<Normaltacho> ergebnistachos = [];
    private IRelayCommand<Saisonart?>? saisonartCommand;
    private IRelayCommand<Saisongruppe?>? saisonstufeCommand;
    private IRelayCommand? artDiagrammCommand;
    private IRelayCommand? verbessernCommand;
    private Kostenkriterium? gewaehlteArt;
    private bool verbessernOffen;

    /// <summary>Holt die Saisonmatrix des besten Plans (beim Rechnen) bzw. des Plans der Bewertung.</summary>
    public Saisonmatrix? Saison
    {
        get => saison;
        private set
        {
            if (SetProperty(ref saison, value))
            {
                OnPropertyChanged(nameof(HatSaison));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es eine Saisonmatrix gibt.</summary>
    public bool HatSaison => Saison is { Wochen.Count: > 0 };

    /// <summary>Holt je Gewicht die Arten von Verstößen als Schalter (unter den Tachos).</summary>
    public IReadOnlyList<Saisongruppe> Saisongruppen
    {
        get => saisongruppen;
        private set => SetProperty(ref saisongruppen, value);
    }

    /// <summary>Holt die Tachos der Bewertung (alle fertig).</summary>
    public IReadOnlyList<Normaltacho> Ergebnistachos
    {
        get => ergebnistachos;
        private set => SetProperty(ref ergebnistachos, value);
    }

    /// <summary>
    /// Holt die Karte der gewählten Art (Peter, 28.11.2026): was sie bedeutet, wo am meisten, und ob sie noch besser ginge – mit
    /// den Vorschlägen zum Ansehen; <c>null</c> ohne Wahl oder vor der Bewertung.
    /// </summary>
    public Kriteriumskarte? Artkarte => gewaehlteArt is Kostenkriterium k ? Kriteriumskarten.FirstOrDefault(x => x.Kriterium == k) : null;

    /// <summary>Holt einen Wert, der angibt, ob es eine Karte zur gewählten Art gibt.</summary>
    public bool HatArtkarte => Artkarte is not null;

    /// <summary>Holt einen Wert, der angibt, ob die Art ein Diagramm hat.</summary>
    public bool HatArtDiagramm => gewaehlteArt is Kostenkriterium k && Kriteriumserklaerung.Diagramm(k) is not null;

    /// <summary>Holt einen Wert, der angibt, ob „Etwas verbessern“ offen ist (alle Kriterien mit dem, was noch ginge).</summary>
    public bool VerbessernOffen
    {
        get => verbessernOffen;
        private set
        {
            if (SetProperty(ref verbessernOffen, value))
            {
                OnPropertyChanged(nameof(VerbessernText));
            }
        }
    }

    /// <summary>Holt den Text des Knopfs „Etwas verbessern“.</summary>
    public string VerbessernText => VerbessernOffen ? "Verbessern schließen" : "Etwas verbessern …";

    /// <summary>
    /// Holt den Befehl, der eine Art wählt (Peter, 28.11.2026): Die Matrix zeigt dann nur ihre Verstöße, darunter steht, ob sie
    /// noch besser ginge. Ein zweiter Klick zeigt wieder alle.
    /// </summary>
    public IRelayCommand<Saisonart?> SaisonartCommand => saisonartCommand ??= new RelayCommand<Saisonart?>(a =>
    {
        if (a is null)
        {
            return;
        }

        ausgeblendet.Clear();
        if (gewaehlteArt == a.Kriterium)
        {
            ArtWaehlen(null);
        }
        else
        {
            ArtWaehlen(a.Kriterium);
            ausgeblendet.UnionWith(Saisongruppen.SelectMany(g => g.Arten).Select(x => x.Kriterium).Where(k => k != a.Kriterium));
        }

        SaisonNeu(null);
    });

    /// <summary>Holt den Befehl, der das Diagramm der gewählten Art im Reiter „Diagramme“ zeigt.</summary>
    public IRelayCommand ArtDiagrammCommand => artDiagrammCommand ??= new RelayCommand(() =>
    {
        if (gewaehlteArt is Kostenkriterium k && Kriteriumserklaerung.Diagramm(k) is { } teil)
        {
            Diagramme?.Zeigen(teil);
            Reiter = 2;
        }
    });

    /// <summary>Holt den Befehl „Etwas verbessern“: zeigt alle Kriterien mit dem, was noch ginge (oder schließt sie).</summary>
    public IRelayCommand VerbessernCommand => verbessernCommand ??= new RelayCommand(() =>
    {
        VerbessernOffen = !VerbessernOffen;
        Reiter = 0;
    });

    /// <summary>Holt den Befehl, der nur die Arten eines Gewichts zeigt (oder wieder alle).</summary>
    public IRelayCommand<Saisongruppe?> SaisonstufeCommand => saisonstufeCommand ??= new RelayCommand<Saisongruppe?>(g =>
    {
        if (g is null)
        {
            return;
        }

        ausgeblendet.Clear();
        ArtWaehlen(null);
        if (!g.NurDiese)
        {
            ausgeblendet.UnionWith(Saisongruppen.Where(x => x.Stufe != g.Stufe).SelectMany(x => x.Arten).Select(a => a.Kriterium));
        }

        SaisonNeu(null);
    });

    /// <summary>Baut die Matrix für einen Plan (nur, wenn es ein anderer ist).</summary>
    /// <param name="s">Die Sitzung.</param>
    /// <param name="plan">Der Plan.</param>
    /// <param name="bewertung">Seine Bewertung.</param>
    /// <param name="vergleichen">Gelöste Verstöße gegenüber dem vorigen Plan grün zeigen (beim Rechnen).</param>
    private void SaisonBilden(Plansitzung s, IReadOnlyList<Spiel> plan, Planbewertung bewertung, bool vergleichen)
    {
        if (ReferenceEquals(plan, saisonPlan))
        {
            return;
        }

        saisonPlan = plan;
        saisonFundstellen = s.Fundstellen(plan);
        saisonPausen = bewertung.Zusatz?.Pausen;
        saisonViele = bewertung.Zusatz?.VieleSperrtermine;
        saisonAnzahlen = Zaehlen(bewertung);
        saisonNamen = [.. bewertung.Mannschaften.Select(m => m.Name)];
        saisonHarte = HarteFehler(bewertung);
        SaisonNeu(vergleichen ? Saison : null);
    }

    /// <summary>Baut die Matrix mit den eingeblendeten Arten neu.</summary>
    private void SaisonNeu(Saisonmatrix? vorher)
    {
        if (saisonPlan is null)
        {
            Saison = null;
            Saisongruppen = [];
            return;
        }

        Dictionary<Kostenkriterium, Verschiebevorschlag> vorschlaege = Vorschlaege();
        Saisonmatrix m = Saisonmatrixbau.Bauen(saisonPlan, saisonNamen, saisonFundstellen, saisonPausen, basisEinteilung, saisonAnzahlen, ausgeblendet, vorher, vorschlaege, saisonViele, hauptfenster.Sitzung?.Optionen);
        Saison = m;
        bool gefiltert = ausgeblendet.Count > 0;
        Saisongruppen =
        [
            .. new[] { Stufe.A, Stufe.B, Stufe.C }.Select(st =>
            {
                List<Saisonart> arten = [.. m.Arten.Where(a => a.Stufe == st).Select(a => a with { Gewaehlt = a.Kriterium == gewaehlteArt, Grenze = eigeneGrenzen.TryGetValue(a.Kriterium, out int g) ? g : null })];
                bool nurDiese = gefiltert && arten.Count > 0 && arten.TrueForAll(a => a.Sichtbar) && m.Arten.Where(a => a.Stufe != st).All(a => !a.Sichtbar);
                string leer = st == Stufe.A && saisonHarte > 0
                    ? string.Create(Deutsch, $"{Zahl(saisonHarte, "Spiel", "Spiele")} ohne gültigen Termin – siehe Terminplan")
                    : "keine Verstöße";
                return new Saisongruppe(st, Kriteriumserklaerung.Stufenwort(st), arten, nurDiese, leer);
            }),
        ];
        ArtwahlGeaendert();
        SelbstVerschieben(vorschlaege);
    }

    /// <summary>Vergisst die Matrix (neue Planung, andere Staffel).</summary>
    private void SaisonLeeren()
    {
        saisonPlan = null;
        saisonFundstellen = [];
        ausgeblendet.Clear();
        ArtWaehlen(null);
        VerbessernOffen = false;
        Kriteriumskarten = [];
        Saison = null;
        Saisongruppen = [];
        Ergebnistachos = [];
    }

    private void ArtWaehlen(Kostenkriterium? k)
    {
        gewaehlteArt = k;
        GrenzeEingabe = k is Kostenkriterium g && eigeneGrenzen.TryGetValue(g, out int wert) ? wert.ToString(CultureInfo.InvariantCulture) : string.Empty;
        GrenzeMeldung = string.Empty;
        OnPropertyChanged(nameof(Artkarte));
        OnPropertyChanged(nameof(HatArtkarte));
        OnPropertyChanged(nameof(HatArtDiagramm));
        ArtwahlGeaendert();
    }

    /// <summary>Die Tachos der Bewertung: wie beim Rechnen, aber fertig.</summary>
    private void ErgebnistachosBilden(Planbewertung bewertung, int spiele, Stand st) =>
        Ergebnistachos =
        [
            .. Normalurteil.Tachos(st.Kriterien, StufeVon, bewertung, spiele, st.Harte, st.UntenA, st.ABest ? st.UntenB : null)
                .Select(t => t with { Zustand = Tachozustand.Fertig }),
        ];
}
