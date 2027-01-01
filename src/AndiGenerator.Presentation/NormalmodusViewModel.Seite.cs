// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Referenz;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Der untere Teil der Seite „Ihr Plan“ (Peter, 01.01.2027: eine Seite statt zwei): Was über den gewählten Plan zu sagen ist, was man mit ihm
/// tun kann, und seine Ansichten.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    private Planansicht ansicht = Planansicht.Mannschaften;
    private PlanQuelle? gezeigteQuelle;
    private Saisonmatrix? planmatrix;
    private (IReadOnlyList<Spiel> Plan, int Liste)? matrixstand;
    private IRelayCommand<string>? ansichtCommand;
    private IRelayCommand? vonHierWeiterCommand;

    /// <summary>Holt, was vom gewählten Plan zu sehen ist.</summary>
    public Planansicht Ansicht
    {
        get => ansicht;
        private set
        {
            if (SetProperty(ref ansicht, value))
            {
                AnsichtGeaendert();
                AnsichtBilden();
            }
        }
    }

    /// <summary>Holt das Urteil über den gewählten Plan; solange es keinen gibt, was die Suche tut.</summary>
    public string Plantitel => Planstand?.Urteil?.Text ?? "Der erste Plan entsteht …";

    /// <summary>Holt einen Wert, der angibt, ob das Urteil gut ist.</summary>
    public bool PlanIstGut => Planstand?.Urteil?.Gut == true;

    /// <summary>Holt, was über den gewählten Plan zu sagen ist.</summary>
    public string Plansatz => Planstand?.Urteil?.Satz ?? string.Empty;

    /// <summary>Holt den Befehl, der die Ansicht wechselt (Parameter: Name aus <see cref="Planansicht"/>).</summary>
    public IRelayCommand<string> AnsichtCommand => ansichtCommand ??= new RelayCommand<string>(n => Ansicht = Enum.Parse<Planansicht>(n!));

    /// <summary>
    /// Holt den Befehl „Weiterrechnen“: ein neuer Lauf vom gewählten Plan aus. Was bei ihm bewiesen nicht besser geht, bleibt, und die ganze
    /// Zeit geht in das Übrige; er selbst bleibt in der Liste.
    /// </summary>
    public IRelayCommand VonHierWeiterCommand => vonHierWeiterCommand ??= new RelayCommand(
        () =>
        {
            if (wahlSitzung is { } s && gezeigterLauf is { Lauf.Plan: { Count: > 0 } plan })
            {
                WahlStarten(s, plan);
            }
        },
        () => !Laeuft && gezeigterLauf is { Lauf.Plan.Count: > 0 } && Planstand?.Urteil?.Spielbar == true);

    /// <summary>Holt einen Wert, der angibt, ob es zum gewählten Plan eine Kurve gibt: nur beim jetzigen Lauf.</summary>
    public bool HatVerlauf => HatKurve && gewaehlt is null;

    /// <summary>Holt einen Wert, der angibt, ob die Kurve zu sehen ist.</summary>
    public bool ZeigtVerlauf => HatVerlauf && Ansicht == Planansicht.Verlauf;

    /// <summary>Holt einen Wert, der angibt, ob die Ziele je Mannschaft zu sehen sind.</summary>
    public bool ZeigtMannschaften => Ansicht == Planansicht.Mannschaften;

    /// <summary>Holt einen Wert, der angibt, ob die Saison zu sehen ist.</summary>
    public bool ZeigtSaisonbild => Ansicht == Planansicht.Saison;

    /// <summary>Holt einen Wert, der angibt, ob der Terminplan zu sehen ist.</summary>
    public bool ZeigtPlantermine => Ansicht == Planansicht.Terminplan;

    /// <summary>Holt einen Wert, der angibt, ob die Diagramme gewählt sind.</summary>
    public bool ZeigtPlandiagramme => Ansicht == Planansicht.Diagramme;

    /// <summary>Holt einen Wert, der angibt, ob statt aller Diagramme die Verstöße des gewählten Ziels zu sehen sind.</summary>
    public bool ZeigtZielbild => ZeigtPlandiagramme && HatPlanbild;

    /// <summary>Holt einen Wert, der angibt, ob alle Diagramme zu sehen sind.</summary>
    public bool ZeigtAlleDiagramme => ZeigtPlandiagramme && !HatPlanbild;

    /// <summary>Holt die Saison des gewählten Plans; ist ein Ziel gewählt, nur mit dessen Verstößen.</summary>
    public Saisonmatrix? Planmatrix
    {
        get => planmatrix;
        private set => SetProperty(ref planmatrix, value);
    }

    /// <summary>Der gewählte Plan als Quelle für Ausgaben und Ansichten; im Ergebnis der alten Planung deren Plan.</summary>
    private PlanQuelle? Ausgabequelle()
    {
        if (!ZeigtWahl)
        {
            return ergebnisQuelle;
        }

        if (gezeigterLauf is not { Lauf.Plan: { Count: > 0 } plan } zeigt)
        {
            return null;
        }

        if (!ReferenceEquals(gezeigteQuelle?.Stand?.Spiele, plan))
        {
            gezeigteQuelle = PlanQuelle.Angezeigt(Gespeicherter is { } l ? FruehererPlan.Bezeichnung(l, Heute) : "Ihr Plan", new Planstand(plan, zeigt.Bewertung));
        }

        return gezeigteQuelle;
    }

    /// <summary>
    /// Exportiert den gewählten Plan. Entsteht er gerade erst, bleibt er so, wie er exportiert ist, in der Liste: Die Suche findet womöglich
    /// noch einen besseren, und dann gäbe es den in click-TT hier nicht mehr.
    /// </summary>
    private async Task ExportierenAsync()
    {
        if (Ausgabequelle() is not { } quelle || !await hauptfenster.PlanExportierenAsync(quelle).ConfigureAwait(true)
            || !ZeigtWahl || !Laeuft || gewaehlt is not null || wahlSitzung is not { } s || quelle.Stand is not { } stand)
        {
            return;
        }

        try
        {
            s.LaufplanSpeichern($"Exportiert am {DateTime.Now.ToString("d.M., H:mm", Deutsch)}", wahlstand?.Zeit ?? TimeSpan.Zero, basisEinteilung.WieMeinl, stand.Spiele);
            FruehereLaden(s);
            ListeNeu();
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            await hauptfenster.Oberflaeche.MeldenAsync("Plan aufheben", "Der Plan ist exportiert, ließ sich aber nicht in die Liste aufnehmen: " + fehler.Message).ConfigureAwait(true);
        }
    }

    private void AnsichtGeaendert()
    {
        OnPropertyChanged(nameof(HatVerlauf));
        OnPropertyChanged(nameof(ZeigtVerlauf));
        OnPropertyChanged(nameof(ZeigtMannschaften));
        OnPropertyChanged(nameof(ZeigtSaisonbild));
        OnPropertyChanged(nameof(ZeigtPlantermine));
        OnPropertyChanged(nameof(ZeigtPlandiagramme));
        OnPropertyChanged(nameof(ZeigtZielbild));
        OnPropertyChanged(nameof(ZeigtAlleDiagramme));
    }

    /// <summary>Bildet, was gerade zu sehen ist; die übrigen Ansichten entstehen erst, wenn man sie wählt.</summary>
    private void AnsichtBilden()
    {
        if (!ZeigtWahl || wahlSitzung is not { } s || gezeigterLauf is not { } zeigt || Ausgabequelle() is not { } quelle)
        {
            return;
        }

        switch (Ansicht)
        {
            case Planansicht.Saison when matrixstand is not { } alt || !ReferenceEquals(alt.Plan, zeigt.Lauf.Plan) || alt.Liste != listenstand:
                matrixstand = (zeigt.Lauf.Plan, listenstand);
                Planmatrix = Saisonbild(s, zeigt.Lauf.Plan, zeigt.Bewertung, zielwahl);
                break;
            case Planansicht.Terminplan:
                (Terminplan ??= new TerminplanAnsichtViewModel(hauptfenster, hauptfenster.AnsichtsId())).Quelle = quelle;
                break;
            case Planansicht.Diagramme when !HatPlanbild:
                (Diagramme ??= new DiagrammAnsichtViewModel(hauptfenster, hauptfenster.AnsichtsId())).Quelle = quelle;
                break;
        }
    }

    private void AnsichtLeeren()
    {
        gezeigteQuelle = null;
        matrixstand = null;
        Planmatrix = null;
        Terminplan = null;
        Diagramme = null;
    }
}
