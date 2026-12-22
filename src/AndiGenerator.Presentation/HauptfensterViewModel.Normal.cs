// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using AndiGenerator.Persistence.ClickTt;
using AndiGenerator.Persistence.Gemeinsam;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Normaler Modus und Expertenmodus (Peter, 29.10.2026): Der normale Modus führt in drei Seiten zum Plan (Dateien, Planung,
/// Ergebnis); der Expertenmodus ist die bisherige Oberfläche. Einmal gewählt, startet das Programm wieder in diesem Modus
/// (<see cref="Programmeinstellungen.Expertenmodus"/>); man kann jederzeit zurück.
/// </summary>
public sealed partial class HauptfensterViewModel
{
    private NormalmodusViewModel? normal;
    private bool istNormal;
    private IRelayCommand? normalCommand;
    private IRelayCommand? experteCommand;

    /// <summary>Holt den normalen Modus (seine drei Seiten).</summary>
    public NormalmodusViewModel Normal => normal ??= new NormalmodusViewModel(this);

    /// <summary>Holt einen Wert, der angibt, ob der normale Modus gewählt ist.</summary>
    public bool IstNormal
    {
        get => istNormal;
        private set
        {
            if (SetProperty(ref istNormal, value))
            {
                OnPropertyChanged(nameof(IstExperte));
                OnPropertyChanged(nameof(ZeigtNormalAnsicht));
                OnPropertyChanged(nameof(AktiverZoom));
                NormalCommand.NotifyCanExecuteChanged();
                ExperteCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob der Expertenmodus gewählt ist.</summary>
    public bool IstExperte => !IstNormal;

    /// <summary>
    /// Holt einen Wert, der angibt, ob die Seiten des normalen Modus das Fenster füllen – nicht, solange der Klassenleiter
    /// die Einrichtung prüft (sie liegt im Expertenteil).
    /// </summary>
    public bool ZeigtNormalAnsicht => IstNormal && !(ZeigtEinrichtung && Normal.EinrichtungAnzeigen);

    /// <summary>
    /// Holt den Befehl „Normal“ (in den normalen Modus wechseln). Auch während einer Generierung: Der normale Modus übernimmt sie
    /// (im Automodus).
    /// </summary>
    public IRelayCommand NormalCommand => normalCommand ??= new RelayCommand(() => ModusWechseln(normal: true), () => !IstNormal && !KompaktRechnet);

    /// <summary>Holt den Befehl „Experte“ (in den Expertenmodus wechseln); eine laufende Planung endet, ihr bester Plan bleibt.</summary>
    public IRelayCommand ExperteCommand => experteCommand ??= new RelayCommand(() => ModusWechseln(normal: false), () => IstNormal);

    /// <summary>Holt die geöffnete Sitzung (für den normalen Modus).</summary>
    internal Plansitzung? Sitzung => sitzung;

    /// <summary>Holt den Plan der laufenden Generierung (den besten bis jetzt), oder <c>null</c>.</summary>
    internal Planstand? LaufenderStand => laufenderStand;

    /// <summary>
    /// Arbeitet in dieser Sitzung im Expertenmodus, ohne die gespeicherte Wahl zu ändern (Fernsteuerung und Tests: Sie
    /// brauchen die Staffel mit ihren Änderungen, nicht nur den Import des normalen Modus).
    /// </summary>
    public void ExpertenmodusFuerDieseSitzung()
    {
        if (IstNormal)
        {
            ModusWechseln(normal: false, speichern: false);
        }
    }

    /// <summary>Öffnet eine Staffel aus abgelegten Dateien (eine XML-Datei, dazu höchstens eine CSV- und eine PDF-Datei).</summary>
    /// <param name="pfade">Die Dateien.</param>
    /// <returns>Erledigt, wenn die Staffel geöffnet ist (oder ein Hinweis kam).</returns>
    internal Task DateienOeffnenAsync(IReadOnlyList<string> pfade) => DateienAuswertenAsync(pfade);

    /// <summary>Exportiert einen Plan als CSV für click-TT (normaler Modus: den besten Plan).</summary>
    /// <param name="quelle">Der Plan.</param>
    /// <returns>Erledigt nach dem Export.</returns>
    internal Task PlanExportierenAsync(PlanQuelle quelle) => CsvExportierenAsync(quelle);

    /// <summary>
    /// Exportiert einen Plan als click-TT-Datei mit dem Plan als bestehendem Spielplan (Peter, 22.12.2026: zur Bewertung im
    /// Meinl-Generator, „vorhandenen Spielplan bewerten“).
    /// </summary>
    /// <param name="quelle">Der Plan.</param>
    /// <returns>Erledigt nach dem Export (oder Abbruch).</returns>
    internal async Task PlanXmlExportierenAsync(PlanQuelle quelle)
    {
        if (sitzung is not Plansitzung s || !s.IstClickTtDatei || PlanFuer(quelle) is not Planstand stand)
        {
            return;
        }

        string? pfad = await oberflaeche.DateiSpeichernAsync("Als click-TT-Datei exportieren", s.Staffel.Name + " Plan.xml", new Dateifilter("click-TT-Dateien", ["*.xml"]));
        if (pfad is null)
        {
            return;
        }

        if (string.Equals(Path.GetFullPath(pfad), Path.GetFullPath(s.Pfad), StringComparison.OrdinalIgnoreCase))
        {
            await oberflaeche.MeldenAsync("Als click-TT-Datei exportieren", "Bitte einen anderen Namen wählen: Die click-TT-Datei der Staffel bleibt unverändert.");
            return;
        }

        try
        {
            s.XmlExportieren(pfad, stand.Spiele);
            Statuszeile = "Plan als click-TT-Datei exportiert: " + pfad;
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException or ClickTtFormatException)
        {
            await oberflaeche.MeldenAsync("Als click-TT-Datei exportieren", fehler.Message);
        }
    }

    /// <summary>Druckt als PDF; der Plan steht in der Auswahl vorn.</summary>
    /// <param name="quelle">Der Plan.</param>
    /// <returns>Erledigt nach dem Druck.</returns>
    internal Task PlanDruckenAsync(PlanQuelle? quelle) => DruckenAsync(quelle);

    /// <summary>Holt die nächste Kennung einer Ansicht (für die Ansichten des normalen Modus).</summary>
    /// <returns>Die Kennung.</returns>
    internal string AnsichtsId() => NaechsteId();

    /// <summary>
    /// Die offenen Punkte der Einrichtung mit ihren Vorschlägen übernehmen (normaler Modus: keine Einrichtung nach dem Öffnen;
    /// Datenpunkte, die eine Eingabe brauchen, bleiben offen).
    /// </summary>
    /// <returns>Erledigt.</returns>
    internal Task EinrichtungUebernehmenAsync() => Einrichtung is null ? Task.CompletedTask : Einrichtung.VorschlaegeUebernehmenAsync();

    /// <summary>Zeigt die Einrichtung der geöffneten Staffel noch einmal (normaler Modus: „Einstellungen durchgehen“).</summary>
    /// <returns><c>true</c>, wenn es etwas durchzugehen gibt; sonst bleibt sie geschlossen.</returns>
    internal bool EinrichtungNeuAnzeigen()
    {
        if (sitzung is not Plansitzung s || Laeuft)
        {
            return false;
        }

        Einrichtung = EinrichtungErstellen(s);
        return Einrichtung is not null;
    }

    /// <summary>
    /// Startet den Automodus für den normalen Modus – ohne Rückfrage zum Sichern: Den besten Plan behält der normale Modus
    /// selbst („Bester Plan (normaler Modus)“).
    /// </summary>
    internal void NormalStarten()
    {
        if (Laeuft || sitzung is null || KompaktAktiv)
        {
            return;
        }

        if (!Automodus)
        {
            VerfahrenWaehlen(true);
        }

        SicherungErledigt();
        Starten();
    }

    /// <summary>Beendet die Generierung für den normalen Modus; der Plan gilt als gesichert (der normale Modus behält den besten).</summary>
    internal void NormalBeenden()
    {
        if (Laeuft)
        {
            Stoppen();
        }

        SicherungErledigt();
    }

    /// <summary>Der laufende Plan gilt als gesichert: keine Rückfrage beim Schließen, Öffnen oder Beenden.</summary>
    internal void SicherungErledigt()
    {
        if (laufenderStand is Planstand l)
        {
            sicherungEntschieden = l.Spiele;
        }
    }

    /// <summary>Nach dem Speichern eines gemerkten Plans im normalen Modus: Planquellen neu, der Plan wird neu gelesen.</summary>
    /// <param name="eintrag">Der gemerkte Plan.</param>
    /// <returns>Seine Planquelle.</returns>
    internal PlanQuelle GemerktenPlanNeuLesen(GemerkterPlanEintrag eintrag)
    {
        gemerkteStaende.Remove(eintrag.Pfad);
        QuellenNeuAufbauen();
        return Planquellen.FirstOrDefault(q => q.Eintrag?.Pfad == eintrag.Pfad) ?? PlanQuelle.Gemerkt(eintrag);
    }

    /// <summary>Meldet, dass sich die Sichtbarkeit der Seiten geändert hat (z. B. Einrichtung prüfen).</summary>
    internal void NormalAnsichtGeaendert()
    {
        OnPropertyChanged(nameof(ZeigtNormalAnsicht));
        OnPropertyChanged(nameof(AktiverZoom));
        ExperteCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Liest den gespeicherten Modus.</summary>
    /// <param name="basis">Der eigene Ordner.</param>
    /// <returns><c>true</c> für den Expertenmodus.</returns>
    private static bool ModusLesen(string basis)
    {
        try
        {
            return Programmeinstellungen.Laden(basis).Expertenmodus;
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void ModusWechseln(bool normal, bool speichern = true)
    {
        bool neuOeffnen = sitzung is Plansitzung offen && offen.NurImSpeicher != normal;
        if (!normal && !neuOeffnen && this.normal is { } n)
        {
            _ = n.VerlassenAsync();
        }

        IstNormal = normal;
        try
        {
            if (speichern)
            {
                (Programmeinstellungen.Laden(eigeneBasis) with { Expertenmodus = !normal }).Speichern(eigeneBasis);
            }
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            Statuszeile = "Der Modus ließ sich nicht speichern: " + fehler.Message;
        }

        if (normal)
        {
            Normal.Aktualisieren();
        }

        // Normaler Modus und Expertenmodus lesen die Staffel verschieden (nur der Import bzw. mit .modifications und Optionen):
        // Die geöffnete Staffel wird für den neuen Modus neu geöffnet.
        if (neuOeffnen && sitzung is Plansitzung s)
        {
            _ = NeuOeffnenAsync(!normal, s.Pfad);
        }
    }

    /// <summary>Öffnet die Staffel nach dem Wechsel des Modus neu; beim Wechsel in den Expertenmodus endet vorher die Planung des normalen Modus.</summary>
    private async Task NeuOeffnenAsync(bool normalVerlassen, string pfad)
    {
        if (normalVerlassen && normal is { } n)
        {
            await n.VerlassenAsync().ConfigureAwait(true);
        }

        await StaffelOeffnenAsync(pfad).ConfigureAwait(true);
    }
}
