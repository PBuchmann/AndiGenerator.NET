// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Domain.Optionen;
using AndiGenerator.Domain.Stammdaten;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Persistence.ClickTt;
using AndiGenerator.Persistence.Csv;
using AndiGenerator.Persistence.Gemeinsam;
using AndiGenerator.Persistence.Optionen;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Application;

/// <summary>
/// Eine geöffnete Staffel (Ablauflogik des Original-Hauptfensters ohne Oberfläche): click-TT-Datei samt
/// <c>.modifications</c> bzw. eigene Plandatei, Optionen und gemerkte Pläne im Staffelordner, Bewertung und CSV-Export.
/// </summary>
public sealed class Plansitzung
{
    /// <summary>Name des eigenen Ordners unter <c>%LOCALAPPDATA%</c>.</summary>
    public const string Ordnername = "AndiGenerator.NET";

    /// <summary>Früherer Name des eigenen Ordners (bis zur Umbenennung in AndiGenerator.NET am 29.09.2026).</summary>
    public const string FruehererOrdnername = "AndiGeneratorNeu";

    /// <summary>Anzeigename des gesicherten Plans.</summary>
    public const string GesicherterPlanName = "Gesicherter Plan";

    /// <summary>Kosten je hartem Fehler im Original (10 × cMaxKostenNoHardError).</summary>
    private const double KostenJeHartemFehler = 10.0 * 1_000_000_000.0;
    private const string Uebernahmevermerk = "uebernommen-aus-AndiGeneratorNeu.txt";

    private readonly DatenKnoten stand;
    private readonly Lock importSperre = new();
    private (DateTime Geaendert, DatenKnoten Knoten)? import;
    private string? sitzungsKriterienstufen;
    private IReadOnlyList<MannschaftsKostenart> sitzungOhne = [];
    private (int Tage, bool Wochenende, int Pause)? sitzungsabstaende;

    private Plansitzung(string pfad, DatenKnoten stand, bool istClickTt, bool ersterStart, string basisordner, string? uebernahmeAus, bool nurImSpeicher = false)
    {
        Pfad = pfad;
        this.stand = stand;
        IstClickTtDatei = istClickTt;
        ErsterStart = ersterStart;
        NurImSpeicher = nurImSpeicher;
        Staffel = Abbilden(stand);
        Staffelordner = Persistence.Gemeinsam.Staffelordner.Pfad(basisordner, Staffel.Name, Staffel.Beginn);
        if (!nurImSpeicher && uebernahmeAus is not null && !Directory.Exists(Staffelordner))
        {
            UebernommenAus = Uebernehmen(Persistence.Gemeinsam.Staffelordner.Pfad(uebernahmeAus, Staffel.Name, Staffel.Beginn), Staffelordner);
        }

        string optionsdatei = Path.Combine(Staffelordner, OptionenDatei.Dateiname);
        Optionen = MitHalbrunde(!nurImSpeicher && File.Exists(optionsdatei) ? OptionenDatei.Laden(optionsdatei).OhneGewichtungen() : Berechnungsoptionen.Standard);
    }

    /// <summary>Pfad der geöffneten Datei.</summary>
    public string Pfad { get; }

    /// <summary>Die Datei ist ein click-TT-Export (Änderungen stehen dann in der <c>.modifications</c>-Datei daneben).</summary>
    public bool IstClickTtDatei { get; }

    /// <summary>click-TT-Datei ohne <c>.modifications</c>: das Original startet dann den Erststart-Assistenten.</summary>
    public bool ErsterStart { get; }

    /// <summary>
    /// Holt einen Wert, der angibt, ob die Sitzung nur mit den Daten arbeitet, die beim Öffnen importiert wurden (normaler
    /// Modus, Peter 17.11.2026): Sie liest die gespeicherten Optionen nicht (die <c>.modifications</c> nur, wenn sie zum Import
    /// gehören, Peter 23.11.2026), verwendet immer die Standardoptionen, plant immer die ganze Runde neu (ohne den bestehenden Spielplan aus click-TT) und schreibt Änderungen
    /// an Daten und Optionen nicht in Dateien – die Daten des Expertenmodus bleiben unberührt. Gemerkte Pläne (das Ergebnis)
    /// werden weiter im Staffelordner gespeichert.
    /// </summary>
    public bool NurImSpeicher { get; }

    /// <summary>Holt einen Wert, der angibt, ob der normale Modus die Korrekturen aus dem Expertenmodus übernommen hat.</summary>
    public bool KorrekturenUebernommen { get; private init; }

    /// <summary>
    /// Holt, was der normale Modus mit den Korrekturen aus dem Expertenmodus gemacht hat („übernommen“ oder warum nicht);
    /// leer, wenn es keine gibt oder die Sitzung im Expertenmodus läuft.
    /// </summary>
    public string Korrekturhinweis { get; private init; } = string.Empty;

    /// <summary>Die Staffel (Stammdaten mit allen Änderungen; bestehender Plan = „in Click-TT vorhandener Plan“).</summary>
    public Staffel Staffel { get; private set; }

    /// <summary>Holt, ob die Staffel mit Kompaktspieltagen geplant wird (ohne Arbeitskopie – wird oft abgefragt).</summary>
    public Kompaktmodus Kompaktmodus => Datenbearbeitung.KompaktmodusVon(stand);

    /// <summary>Ordner für Optionen und gemerkte Pläne (gleicher Aufbau wie beim Original, Basis siehe <see cref="EigeneBasis"/>).</summary>
    public string Staffelordner { get; }

    /// <summary>Staffelordner des Originals, aus dem Optionen und gemerkte Pläne beim ersten Öffnen kopiert wurden; sonst <c>null</c>.</summary>
    public string? UebernommenAus { get; }

    /// <summary>Holt die mit der Staffel gespeicherte Einteilung der Kriterien (leer ohne eigene), auch wenn in dieser Sitzung eine andere gilt.</summary>
    public string GespeicherteKriterienstufen => stand.Lesen(StaffelAbbildung.KriterienAttribut);

    /// <summary>Aktuelle Berechnungsoptionen (bei „(HR)“ bzw. „(FR)“ im Klassennamen immer mit der passenden Halbrunde).</summary>
    public Berechnungsoptionen Optionen { get; private set; }

    /// <summary>Die Optionen weichen von den Standardoptionen ab (Original <c>getDiffToDefault</c>).</summary>
    public bool OptionenWeichenVomStandardAb => !Gleich(Optionen, MitHalbrunde(Berechnungsoptionen.Standard));

    /// <summary>
    /// Holt die vom Klassennamen vorgegebene Rundenplanung (nicht im Original): „(HR)“ → nur Hinrunde, „(FR)“ → nur
    /// Rückrunde; sonst <c>null</c>.
    /// </summary>
    public Rundenplanung? VorgegebeneRundenplanung => Halbrundenname.Kennzeichen(Staffel.Name) switch
    {
        Halbrundenkennzeichen.Hinrunde => Rundenplanung.NurVorrunde,
        Halbrundenkennzeichen.Rueckrunde => Rundenplanung.NurRueckrunde,
        _ => null,
    };

    /// <summary>
    /// Basis der Staffelordner von AndiGenerator.NET: <c>%LOCALAPPDATA%\AndiGenerator.NET</c>. Die Daten des Originals
    /// (<c>%LOCALAPPDATA%\Andi-Generator</c>) werden nur gelesen und beim ersten Öffnen einer Staffel kopiert, nie verändert.
    /// </summary>
    /// <returns>Der Pfad.</returns>
    public static string EigeneBasis() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Ordnername);

    /// <summary>
    /// Liefert <see cref="EigeneBasis"/> und übernimmt dabei einmalig die Staffelordner aus dem früheren eigenen Ordner
    /// <c>%LOCALAPPDATA%\AndiGeneratorNeu</c>. Scheitert das Kopieren, wird ohne die alten Daten weitergearbeitet.
    /// </summary>
    /// <returns>Der Pfad.</returns>
    public static string EigeneBasisVorbereiten()
    {
        string basis = EigeneBasis();
        try
        {
            FruehereDatenUebernehmen(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), FruehererOrdnername), basis);
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            // Die alten Daten bleiben unverändert liegen; der Anwender kann sie von Hand kopieren.
        }

        return basis;
    }

    /// <summary>
    /// Kopiert einmalig alles außer den Build-Ausgaben (<c>artifacts</c>) aus einem früheren eigenen Ordner in die Basis.
    /// Vorhandene Dateien werden nie überschrieben, der frühere Ordner wird nicht verändert. Ein Vermerk in der Basis
    /// verhindert, dass später gelöschte Pläne wieder auftauchen.
    /// </summary>
    /// <param name="frueher">Der frühere Ordner.</param>
    /// <param name="basis">Die neue Basis.</param>
    /// <returns><c>true</c>, wenn übernommen wurde.</returns>
    public static bool FruehereDatenUebernehmen(string frueher, string basis)
    {
        ArgumentException.ThrowIfNullOrEmpty(frueher);
        ArgumentException.ThrowIfNullOrEmpty(basis);
        string vermerk = Path.Combine(basis, Uebernahmevermerk);
        if (!Directory.Exists(frueher) || File.Exists(vermerk))
        {
            return false;
        }

        IEnumerable<string> ordner = Directory.EnumerateDirectories(frueher)
            .Where(o => !string.Equals(Path.GetFileName(o), "artifacts", StringComparison.OrdinalIgnoreCase));
        foreach (string quelle in ordner)
        {
            Zusammenfuehren(quelle, Path.Combine(basis, Path.GetFileName(quelle)));
        }

        Directory.CreateDirectory(basis);
        string zeitpunkt = DateTime.Now.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
        File.WriteAllText(vermerk, $"Staffelordner übernommen aus {frueher} am {zeitpunkt}.{Environment.NewLine}");
        return true;
    }

    /// <summary>Basis der Staffelordner des Originals (<c>%LOCALAPPDATA%</c>).</summary>
    /// <returns>Der Pfad.</returns>
    public static string OriginalBasis() => Persistence.Gemeinsam.Staffelordner.StandardBasis();

    /// <summary>Öffnet eine click-TT-Exportdatei oder eine eigene Plandatei (Original <c>OpenFile</c>).</summary>
    /// <param name="pfad">Pfad der Datei.</param>
    /// <param name="basisordner">Basis der Staffelordner; <c>null</c> = <c>%LOCALAPPDATA%</c> wie im Original.</param>
    /// <param name="uebernahmeAus">
    /// Basis, aus der Optionen und gemerkte Pläne kopiert werden, wenn der Staffelordner noch nicht existiert
    /// (z. B. <see cref="OriginalBasis"/>); <c>null</c> = keine Übernahme.
    /// </param>
    /// <returns>Die geöffnete Staffel.</returns>
    /// <exception cref="ClickTtFormatException">Die click-TT-Datei ist ungültig.</exception>
    /// <exception cref="PlanDatenFormatException">Die Plandatei oder die <c>.modifications</c> ist ungültig.</exception>
    public static Plansitzung Oeffnen(string pfad, string? basisordner = null, string? uebernahmeAus = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(pfad);
        string basis = basisordner ?? Persistence.Gemeinsam.Staffelordner.StandardBasis();
        if (!ClickTtLeser.IstClickTtDatei(pfad))
        {
            return new Plansitzung(pfad, PlanDatenDatei.Laden(pfad), istClickTt: false, ersterStart: false, basis, uebernahmeAus);
        }

        DatenKnoten stand = ClickTtNachPlanDaten.Laden(pfad);
        string modifikationen = ModifikationenPfad(pfad);
        bool vorhanden = File.Exists(modifikationen);
        if (vorhanden)
        {
            stand.Zusammenfuehren(PlanDatenDatei.Laden(modifikationen));
        }

        return new Plansitzung(pfad, stand, istClickTt: true, ersterStart: !vorhanden, basis, uebernahmeAus);
    }

    /// <summary>
    /// Öffnet eine click-TT-Exportdatei oder eine eigene Plandatei nur mit ihrem Inhalt (normaler Modus, siehe
    /// <see cref="NurImSpeicher"/>): ohne gespeicherte Optionen, ohne bestehenden Spielplan. Die Korrekturen aus dem
    /// Expertenmodus (<c>.modifications</c>) gelten mit, wenn sie zu diesem Import gehören (<see cref="Korrekturabgleich"/>);
    /// sonst bleiben sie unberücksichtigt, und <see cref="Korrekturhinweis"/> sagt warum.
    /// </summary>
    /// <param name="pfad">Pfad der Datei.</param>
    /// <param name="basisordner">Basis der Staffelordner (für das Ergebnis); <c>null</c> = <c>%LOCALAPPDATA%</c> wie im Original.</param>
    /// <returns>Die geöffnete Staffel.</returns>
    /// <exception cref="ClickTtFormatException">Die click-TT-Datei ist ungültig.</exception>
    /// <exception cref="PlanDatenFormatException">Die Plandatei ist ungültig.</exception>
    public static Plansitzung OeffnenNurImport(string pfad, string? basisordner = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(pfad);
        string basis = basisordner ?? Persistence.Gemeinsam.Staffelordner.StandardBasis();
        bool clickTt = ClickTtLeser.IstClickTtDatei(pfad);
        DatenKnoten stand = clickTt ? ClickTtNachPlanDaten.Laden(pfad) : PlanDatenDatei.Laden(pfad);
        string modifikationen = ModifikationenPfad(pfad);
        string hinweis = string.Empty;
        bool uebernommen = false;
        if (clickTt && File.Exists(modifikationen))
        {
            DatenKnoten korrekturen = PlanDatenDatei.Laden(modifikationen);
            if (Korrekturabgleich.Grund(stand, korrekturen) is string grund)
            {
                hinweis = grund;
            }
            else
            {
                // Nur die Daten: Einteilung und Grenzen der Kriterien gehören zur Planung im Expertenmodus.
                string stufen = stand.Lesen(StaffelAbbildung.KriterienAttribut);
                string grenzen = stand.Lesen(StaffelAbbildung.GrenzenAttribut);
                stand.Zusammenfuehren(korrekturen);
                stand.Setzen(StaffelAbbildung.KriterienAttribut, stufen);
                stand.Setzen(StaffelAbbildung.GrenzenAttribut, grenzen);
                uebernommen = true;
                hinweis = "Korrekturen aus dem Expertenmodus übernommen";
            }
        }

        return new Plansitzung(pfad, stand, clickTt, ersterStart: clickTt && !uebernommen, basis, uebernahmeAus: null, nurImSpeicher: true)
        {
            KorrekturenUebernommen = uebernommen,
            Korrekturhinweis = hinweis,
        };
    }

    /// <summary>
    /// Legt eine leere eigene Plandatei zur komplett manuellen Eingabe an (Original <c>MenuNewClick</c>:
    /// <c>&lt;andigenerator&gt;&lt;plan/&gt;&lt;/andigenerator&gt;</c>). Eine vorhandene Datei wird wie im Original überschrieben.
    /// </summary>
    /// <param name="pfad">Pfad der neuen Datei.</param>
    /// <exception cref="IOException">Die Datei konnte nicht geschrieben werden.</exception>
    public static void NeueDateiAnlegen(string pfad)
    {
        ArgumentException.ThrowIfNullOrEmpty(pfad);
        PlanDatenDatei.Speichern(pfad, new DatenKnoten("plan"));
    }

    /// <summary>Pfad der Änderungsdatei zu einer click-TT-Datei (Original <c>cModificationExtension</c>).</summary>
    /// <param name="pfad">Pfad der click-TT-Datei.</param>
    /// <returns>Gleicher Pfad mit der Endung <c>.modifications</c>.</returns>
    public static string ModifikationenPfad(string pfad) => Path.ChangeExtension(pfad, ".modifications");

    /// <summary>Erzeugt eine Arbeitskopie der Spielplandaten für den Dialog „Spielplandaten bearbeiten“.</summary>
    /// <returns>Die Arbeitskopie; der Standard ist bei click-TT-Dateien der unveränderte Import.</returns>
    public Datenbearbeitung DatenBearbeiten() =>
        new(stand, IstClickTtDatei ? () => Import().Kopie() : null) { FreitagZaehltZumWochenende = Optionen.FreitagZaehltZumWochenende };

    /// <summary>
    /// Übernimmt eine bearbeitete Arbeitskopie wie das Original (<c>DoOnAfterPlanChanged</c> mit <c>SavePlan</c>): Bei
    /// click-TT-Dateien wird die Differenz zum Import als <c>.modifications</c> gespeichert, eigene Plandateien werden
    /// ganz gespeichert. Danach gelten die neuen Stammdaten; der Staffelordner bleibt wie im Original derselbe.
    /// </summary>
    /// <param name="bearbeitung">Die Arbeitskopie aus <see cref="DatenBearbeiten"/>.</param>
    /// <exception cref="IOException">Die Datei konnte nicht geschrieben werden.</exception>
    public void DatenUebernehmen(Datenbearbeitung bearbeitung)
    {
        ArgumentNullException.ThrowIfNull(bearbeitung);
        Staffel neu = Abbilden(bearbeitung.Arbeitsstand);
        if (NurImSpeicher)
        {
            // Normaler Modus: nur in dieser Sitzung, nichts in Dateien.
        }
        else if (IstClickTtDatei)
        {
            DatenKnoten differenz = DatenKnoten.Differenz(bearbeitung.Arbeitsstand, Import().Kopie());
            PlanDatenDatei.Speichern(ModifikationenPfad(Pfad), differenz);
        }
        else
        {
            PlanDatenDatei.Speichern(Pfad, bearbeitung.Arbeitsstand);
        }

        stand.Zuweisen(bearbeitung.Arbeitsstand);
        Staffel = sitzungsKriterienstufen is { } nurHier ? neu with { Kriterienstufen = nurHier } : neu;
    }

    /// <summary>
    /// Speichert die vom Staffelleiter gewählte Einteilung der Kriterien (Stufen A, B, C mit Reihenfolge) mit den
    /// Spielplandaten: bei click-TT-Dateien in der <c>.modifications</c>, sonst in der Plandatei (Attribut am Knoten
    /// <c>plan</c>, das der alte AndiGenerator übernimmt, ohne es zu beachten).
    /// </summary>
    /// <param name="text">Die Einteilung als Text (<c>Stufeneinteilung.Text</c>).</param>
    /// <exception cref="IOException">Die Datei konnte nicht geschrieben werden.</exception>
    public void KriterienstufenSpeichern(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        sitzungsKriterienstufen = null;
        Datenbearbeitung bearbeitung = DatenBearbeiten();
        bearbeitung.Arbeitsstand.Setzen(StaffelAbbildung.KriterienAttribut, text);
        DatenUebernehmen(bearbeitung);
    }

    /// <summary>
    /// Speichert die Grenzen des Staffelleiters je Kriterium (Qualitätsansicht, Automodus) mit den Spielplandaten – wie die
    /// Einteilung der Kriterien.
    /// </summary>
    /// <param name="text">Die Grenzen als Text (<c>Kriteriengrenzen.Text</c>), leer für keine.</param>
    /// <exception cref="IOException">Die Datei konnte nicht geschrieben werden.</exception>
    public void KriteriengrenzenSpeichern(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Datenbearbeitung bearbeitung = DatenBearbeiten();
        bearbeitung.Arbeitsstand.Setzen(StaffelAbbildung.GrenzenAttribut, text);
        DatenUebernehmen(bearbeitung);
    }

    /// <summary>
    /// Rechnet in dieser Sitzung mit der Standard-Einteilung der Kriterien, ohne die gespeicherte zu überschreiben (wie
    /// <see cref="StandardoptionenFuerDieseSitzung"/>). Ändert der Staffelleiter die Einteilung, gilt und speichert er seine.
    /// </summary>
    public void StandardKriterienstufenFuerDieseSitzung() => KriterienstufenFuerDieseSitzung(string.Empty);

    /// <summary>
    /// Rechnet in dieser Sitzung mit einer vorgegebenen Einteilung der Kriterien (Peter, 20.12.2026: die des Verbands), ohne die
    /// gespeicherte zu überschreiben. Ändert der Staffelleiter die Einteilung, gilt und speichert er seine.
    /// </summary>
    /// <param name="text">Die Einteilung als Text (<c>Stufeneinteilung.Text</c>); leer für den Standard.</param>
    public void KriterienstufenFuerDieseSitzung(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        sitzungsKriterienstufen = text;
        Staffel = Staffel with { Kriterienstufen = text };
    }

    /// <summary>Übernimmt neue Optionen und speichert sie im Staffelordner.</summary>
    /// <param name="neu">Neue Optionen.</param>
    public void OptionenSpeichern(Berechnungsoptionen neu)
    {
        ArgumentNullException.ThrowIfNull(neu);
        Directory.CreateDirectory(Staffelordner);
        Optionen = MitHalbrunde(neu);
        if (NurImSpeicher)
        {
            return;
        }

        OptionenDatei.Speichern(Path.Combine(Staffelordner, OptionenDatei.Dateiname), OhneProfil(Optionen));
    }

    /// <summary>
    /// Entfernt aus den gespeicherten Optionen die Abstände (Peter, 26.12.2026: beim Wechsel des Verbandsprofils), damit beim nächsten
    /// Öffnen die des Profils gelten. Die übrigen gespeicherten Einstellungen bleiben.
    /// </summary>
    public void GespeicherteAbstaendeEntfernen()
    {
        string datei = Path.Combine(Staffelordner, OptionenDatei.Dateiname);
        if (NurImSpeicher || !File.Exists(datei))
        {
            return;
        }

        Berechnungsoptionen gespeichert = OptionenDatei.Laden(datei);
        Berechnungsoptionen neu = MitStandardabstaenden(gespeichert);
        if ((gespeichert.Mindestabstand, gespeichert.WochenendeDazwischen, gespeichert.MindestpauseHeimAuswaerts)
            != (neu.Mindestabstand, neu.WochenendeDazwischen, neu.MindestpauseHeimAuswaerts))
        {
            OptionenDatei.Speichern(datei, neu);
        }
    }

    /// <summary>Rechnet in dieser Sitzung mit einer Wahl, ob parallele Spiele zählen, ohne sie zu speichern.</summary>
    /// <param name="beachten">Die Wahl; <c>null</c> = wie im Verbandsprofil.</param>
    public void ParalleleFuerDieseSitzung(bool? beachten) => Optionen = Optionen with { ParalleleBeachten = beachten };

    /// <summary>Speichert die Wahl, ob parallele Spiele zählen; die übrigen gespeicherten Einstellungen bleiben.</summary>
    /// <param name="beachten">Die Wahl; <c>null</c> = wie im Verbandsprofil.</param>
    public void ParalleleSpeichern(bool? beachten)
    {
        ParalleleFuerDieseSitzung(beachten);
        if (NurImSpeicher)
        {
            return;
        }

        string datei = Path.Combine(Staffelordner, OptionenDatei.Dateiname);
        Berechnungsoptionen gespeichert = File.Exists(datei) ? OptionenDatei.Laden(datei) : Berechnungsoptionen.Standard;
        if (gespeichert.ParalleleBeachten != beachten)
        {
            Directory.CreateDirectory(Staffelordner);
            OptionenDatei.Speichern(datei, gespeichert with { ParalleleBeachten = beachten });
        }
    }

    /// <summary>
    /// Lässt in dieser Sitzung die Kostenarten weg, die der Verband nicht prüft (Peter, 22.12.2026), ohne die gespeicherten Optionen
    /// zu ändern. Eine Kostenart mit eigener Gewichtung (nicht „normal“) bleibt, wie der Staffelleiter sie eingestellt hat.
    /// </summary>
    /// <param name="arten">Die Kostenarten; leer, wenn alle zählen.</param>
    public void KostenartenWeglassenFuerDieseSitzung(IReadOnlyList<MannschaftsKostenart> arten)
    {
        ArgumentNullException.ThrowIfNull(arten);
        Gewichtung[] je = [.. Optionen.JeKostenart.Select((g, i) => g == Gewichtung.NichtBeruecksichtigen && sitzungOhne.Contains((MannschaftsKostenart)i) ? Gewichtung.Normal : g)];
        sitzungOhne = [.. arten.Where(a => je[(int)a] == Gewichtung.Normal)];
        foreach (MannschaftsKostenart a in sitzungOhne)
        {
            je[(int)a] = Gewichtung.NichtBeruecksichtigen;
        }

        Optionen = Optionen with { JeKostenart = je };
    }

    /// <summary>
    /// Rechnet in dieser Sitzung mit den Standardoptionen, ohne die gespeicherten Optionen zu überschreiben.
    /// Das Original setzt sie in diesem Fall zurück und speichert sofort (Befund #34); hier bleibt die Datei unverändert. Ob parallele
    /// Spiele zählen, bleibt: Das ist schon beim Verbandsprofil gewählt.
    /// </summary>
    public void StandardoptionenFuerDieseSitzung() =>
        Optionen = MitHalbrunde(Berechnungsoptionen.Standard with { ParalleleBeachten = Optionen.ParalleleBeachten });

    /// <summary>
    /// Rechnet in dieser Sitzung mit den Abständen des Verbands (Peter, 20.12.2026), ohne die gespeicherten Optionen zu ändern;
    /// gespeichert wird erst, wenn der Staffelleiter die Einstellungen ändert.
    /// </summary>
    /// <param name="mindestabstand">Mindestabstand in Tagen.</param>
    /// <param name="wochenendeDazwischen">Höchstens ein Spiel je Kalenderwoche.</param>
    /// <param name="mindestpause">Mindestpause zwischen Heim- und Auswärtsspiel in Stunden (0 = aus).</param>
    public void AbstaendeFuerDieseSitzung(int mindestabstand, bool wochenendeDazwischen, int mindestpause)
    {
        sitzungsabstaende = (mindestabstand, wochenendeDazwischen, mindestpause);
        Optionen = Optionen with { Mindestabstand = mindestabstand, WochenendeDazwischen = wochenendeDazwischen, MindestpauseHeimAuswaerts = mindestpause };
    }

    /// <summary>
    /// Vorschlag zur Rundenplanung wie im Original beim Öffnen (ohne die fest einkodierte Corona-Abfrage 2020). Neu: Bei
    /// „(HR)“ bzw. „(FR)“ im Klassennamen ist die Halbrunde vorgegeben, es gibt also keinen Vorschlag.
    /// </summary>
    /// <param name="heute">Heutiges Datum.</param>
    /// <returns>Der Vorschlag oder <see cref="Rundenvorschlag.Keiner"/>.</returns>
    public Rundenvorschlag RundeVorschlagen(DateOnly heute)
    {
        if (VorgegebeneRundenplanung is not null)
        {
            return Rundenvorschlag.Keiner;
        }

        // Normaler Modus: immer die ganze Runde, auch wenn ein Teil der Zeit schon vorbei ist (Peter, 17.11.2026). Eine kurze
        // Saison (unter sechs Monaten) ist dagegen von Natur aus eine Halbrunde.
        bool kurz = Staffel.Beginn is DateOnly b && Staffel.Ende is DateOnly e && Math.Abs(e.DayNumber - b.DayNumber) < 6 * 30;
        if (NurImSpeicher && !kurz)
        {
            return Rundenvorschlag.Keiner;
        }

        if (Staffel.Beginn is DateOnly beginn && Staffel.Ende is DateOnly ende
            && Math.Abs(ende.DayNumber - beginn.DayNumber) < 6 * 30
            && Optionen.Rundenplanung != Rundenplanung.Halbrunde)
        {
            return Rundenvorschlag.Halbrunde;
        }

        if (Staffel.Rueckrundenbeginn is DateOnly rueckrunde
            && Math.Abs(heute.DayNumber - rueckrunde.DayNumber) < 60
            && Optionen.Rundenplanung is not (Rundenplanung.NurRueckrunde or Rundenplanung.Corona))
        {
            return Rundenvorschlag.NurRueckrunde;
        }

        return Rundenvorschlag.Keiner;
    }

    /// <summary>Gemerkte Pläne im Staffelordner, neueste zuerst.</summary>
    /// <returns>Die Einträge.</returns>
    public IReadOnlyList<GemerkterPlanEintrag> GemerktePlaene() => Persistence.Gemeinsam.Staffelordner.GemerktePlaene(Staffelordner);

    /// <summary>Speichert einen Plan unter einem Namen (Original „Plan merken“; ein gleichnamiger Plan wird ersetzt).</summary>
    /// <param name="name">Anzeigename.</param>
    /// <param name="spiele">Spiele des Plans.</param>
    /// <returns>Der neue Eintrag.</returns>
    public GemerkterPlanEintrag PlanMerken(string name, IEnumerable<Spiel> spiele)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(spiele);
        Directory.CreateDirectory(Staffelordner);
        string pfad = Persistence.Gemeinsam.Staffelordner.GemerkterPlanPfad(Staffelordner, name.Trim());
        GespeicherterPlanDatei.Speichern(pfad, spiele.Select(s => new GespeichertesSpiel(s.Zeitpunkt, s.Heim, s.Gast, s.Spiellokal)));
        return new GemerkterPlanEintrag(name.Trim(), pfad, File.GetLastWriteTime(pfad));
    }

    /// <summary>Der gesicherte Plan der Staffel, sofern es ihn gibt.</summary>
    /// <returns>Der Eintrag (Name „Gesicherter Plan“) oder <c>null</c>.</returns>
    public GemerkterPlanEintrag? GesicherterPlan()
    {
        string pfad = Persistence.Gemeinsam.Staffelordner.GesicherterPlanPfad(Staffelordner);
        return File.Exists(pfad) ? new GemerkterPlanEintrag(GesicherterPlanName, pfad, File.GetLastWriteTime(pfad)) : null;
    }

    /// <summary>Sichert einen Plan als gesicherten Plan der Staffel (ein bisher gesicherter wird ersetzt).</summary>
    /// <param name="spiele">Spiele des Plans.</param>
    /// <returns>Der Eintrag.</returns>
    public GemerkterPlanEintrag PlanSichern(IEnumerable<Spiel> spiele)
    {
        ArgumentNullException.ThrowIfNull(spiele);
        Directory.CreateDirectory(Staffelordner);
        string pfad = Persistence.Gemeinsam.Staffelordner.GesicherterPlanPfad(Staffelordner);
        GespeicherterPlanDatei.Speichern(pfad, spiele.Select(s => new GespeichertesSpiel(s.Zeitpunkt, s.Heim, s.Gast, s.Spiellokal)));
        return new GemerkterPlanEintrag(GesicherterPlanName, pfad, File.GetLastWriteTime(pfad));
    }

    /// <summary>Lädt die Spiele eines gemerkten Plans.</summary>
    /// <param name="eintrag">Eintrag aus <see cref="GemerktePlaene"/>.</param>
    /// <returns>Die Spiele, mit Spiellokal, sofern gespeichert (Kompaktspieltage: der Ausrichter).</returns>
    /// <exception cref="PlanDatenFormatException">Die Datei ist ungültig.</exception>
    public IReadOnlyList<Spiel> GemerktenPlanLaden(GemerkterPlanEintrag eintrag)
    {
        PruefenGehoertZurStaffel(eintrag);
        return GespeicherterPlanDatei.Laden(eintrag.Pfad).Select(s => new Spiel(s.Zeitpunkt, s.Heim, s.Gast, s.Spiellokal)).ToList();
    }

    /// <summary>Entfernt einen gemerkten Plan.</summary>
    /// <param name="eintrag">Eintrag aus <see cref="GemerktePlaene"/>.</param>
    public void GemerktenPlanEntfernen(GemerkterPlanEintrag eintrag)
    {
        PruefenGehoertZurStaffel(eintrag);
        File.Delete(eintrag.Pfad);
    }

    /// <summary>Die besten Pläne früherer Läufe, der neueste zuerst; nur solche mit genau den Mannschaften dieser Staffel.</summary>
    /// <returns>Die Läufe.</returns>
    public IReadOnlyList<Laufplan> Laufplaene()
    {
        var namen = Staffel.Mannschaften.Select(m => m.Name).ToHashSet(StringComparer.Ordinal);
        return [.. Laufplandatei.Alle(Staffelordner).Where(l => namen.SetEquals(l.Spiele.SelectMany(s => new[] { s.Heim, s.Gast })))];
    }

    /// <summary>Hebt den besten Plan eines Laufs auf.</summary>
    /// <param name="name">Ein eigener Name, oder leer.</param>
    /// <param name="rechenzeit">Wie lange gerechnet wurde.</param>
    /// <param name="wieMeinl">Ob nach der Wertung des Meinl-Generators gerechnet wurde.</param>
    /// <param name="spiele">Die Spiele.</param>
    /// <param name="wunsch">Was beim Nachoptimieren gewünscht war, oder leer.</param>
    /// <returns>Der Lauf.</returns>
    public Laufplan LaufplanSpeichern(string name, TimeSpan rechenzeit, bool wieMeinl, IEnumerable<Spiel> spiele, string wunsch = "")
    {
        ArgumentNullException.ThrowIfNull(spiele);
        return Laufplandatei.Speichern(Staffelordner, name, DateTime.Now, rechenzeit, wieMeinl, spiele.Select(s => new GespeichertesSpiel(s.Zeitpunkt, s.Heim, s.Gast, s.Spiellokal)), wunsch);
    }

    /// <summary>Gibt dem Plan eines früheren Laufs einen anderen Namen.</summary>
    /// <param name="lauf">Der Lauf aus <see cref="Laufplaene"/>.</param>
    /// <param name="name">Der Name, oder leer.</param>
    /// <returns>Der Lauf mit dem neuen Namen; der alte, wenn es ihn nicht mehr gibt.</returns>
    public Laufplan LaufplanUmbenennen(Laufplan lauf, string name)
    {
        ArgumentNullException.ThrowIfNull(lauf);
        return Laufplaene().Any(l => l.Pfad == lauf.Pfad) ? Laufplandatei.Umbenennen(lauf, name) : lauf;
    }

    /// <summary>Löscht den Plan eines früheren Laufs.</summary>
    /// <param name="lauf">Der Lauf aus <see cref="Laufplaene"/>.</param>
    public void LaufplanLoeschen(Laufplan lauf)
    {
        ArgumentNullException.ThrowIfNull(lauf);
        if (Laufplaene().Any(l => l.Pfad == lauf.Pfad))
        {
            File.Delete(lauf.Pfad);
        }
    }

    /// <summary>Bewertet einen Plan dieser Staffel wie der Kosten-Tab des Originals (mit Meldungen).</summary>
    /// <param name="spiele">Spiele des Plans.</param>
    /// <returns>Die Bewertung.</returns>
    public Planbewertung Bewerten(IReadOnlyList<Spiel> spiele) =>
        Referenzbewertung.Bewerten(Staffel with { BestehenderSpielplan = spiele }, Optionen);

    /// <summary>Terminwünsche aller Mannschaften mit Auswertung (Tab „Terminwünsche“ des Originals, unabhängig vom Plan).</summary>
    /// <returns>Die Übersicht.</returns>
    public Terminwunschuebersicht Terminwuensche() => Terminwunschauswertung.Ermitteln(Staffel, Optionen);

    /// <summary>Spiele der Nachbarmannschaften je Mannschaft (Tab „Termine der Nachbarmannschaften“ des Originals).</summary>
    /// <returns>Je Mannschaft die Nachbartermine nach Tagen.</returns>
    public IReadOnlyList<MannschaftsNachbartermine> Nachbartermine() => Nachbarterminauswertung.Ermitteln(Staffel, Optionen);

    /// <summary>
    /// Daten der Diagramme (Tab „Diagramme“ des Originals) für einen Plan; im Kompaktmodus mit den Spieltagen und ihren
    /// Ausrichtern.
    /// </summary>
    /// <param name="spiele">Spiele des Plans.</param>
    /// <returns>Die Diagrammdaten.</returns>
    public Diagrammdaten Diagramme(IReadOnlyList<Spiel> spiele)
    {
        Diagrammdaten daten = Diagrammauswertung.Ermitteln(Staffel with { BestehenderSpielplan = spiele }, Optionen);
        return Kompaktmodus is Kompaktmodus.Ein or Kompaktmodus.Bestaetigt
            ? daten with { Kompakttage = Kompaktplanung.Ausrichtertage(spiele) }
            : daten;
    }

    /// <summary>Terminplan mit den Hinweisen und Nachbarterminen des Originals (Tab „Terminplan“).</summary>
    /// <param name="spiele">Spiele des Plans.</param>
    /// <returns>Die notwendigen Spiele in der Reihenfolge des Originals.</returns>
    public IReadOnlyList<Terminplanzeile> Terminplan(IReadOnlyList<Spiel> spiele) =>
        Terminplanauswertung.Zeilen(Staffel with { BestehenderSpielplan = spiele }, Optionen);

    /// <summary>Abweichungen der aktuellen Optionen vom Standard (Rückfrage beim Öffnen wie im Original), ohne das, was nur das Verbandsprofil vorgibt.</summary>
    /// <returns>Die Meldungen; leer, wenn alles Standard ist.</returns>
    public IReadOnlyList<string> AbweichungenVomStandard() => Optionsabweichungen.Meldungen(OhneProfil(Optionen), Staffel);

    /// <summary>Hinweise für den ersten Start (nur sinnvoll, wenn <see cref="ErsterStart"/> gesetzt ist).</summary>
    /// <returns>Die Hinweise.</returns>
    public IReadOnlyList<Erststarthinweis> Erststarthinweise() => Erststart.Hinweise(Staffel);

    /// <summary>Automatisch ermittelte Enddaten der 1. und 3. Viertelrunde für die Doppelrunde.</summary>
    /// <returns>Die beiden Daten.</returns>
    public (DateOnly Mitte1, DateOnly Mitte2) AutomatischeRundenmitten() => Referenzbewertung.AutomatischeRundenmitten(Staffel, Optionen);

    /// <summary>Übernimmt einen Rundenvorschlag in die Optionen und speichert sie (Original: Rückfrage beim Öffnen).</summary>
    /// <param name="vorschlag">Der Vorschlag; <see cref="Rundenvorschlag.Keiner"/> ändert nichts.</param>
    public void RundeUebernehmen(Rundenvorschlag vorschlag)
    {
        Rundenplanung? neu = vorschlag switch
        {
            Rundenvorschlag.Halbrunde => Rundenplanung.Halbrunde,
            Rundenvorschlag.NurRueckrunde => Rundenplanung.NurRueckrunde,
            _ => null,
        };
        if (neu is Rundenplanung runde)
        {
            OptionenSpeichern(Optionen with { Rundenplanung = runde });
        }
    }

    /// <summary>Meldungen einer Mannschaft zu einer Kostenart (Dialog beim Klick auf eine Zelle der Kostentabelle im Original).</summary>
    /// <param name="spiele">Spiele des Plans.</param>
    /// <param name="mannschaftsName">Name der Mannschaft.</param>
    /// <param name="art">Kostenart.</param>
    /// <returns>Die Meldungen; leer, wenn keine anfallen.</returns>
    public IReadOnlyList<string> Meldungen(IReadOnlyList<Spiel> spiele, string mannschaftsName, MannschaftsKostenart art) =>
        Referenzbewertung.Meldungen(Staffel with { BestehenderSpielplan = spiele }, Optionen, mannschaftsName, art);

    /// <summary>Wo die Verstöße des Plans liegen: je Mannschaft und Kostenart die betroffenen Tage (Saisonmatrix).</summary>
    /// <param name="spiele">Spiele des Plans.</param>
    /// <returns>Die Fundstellen.</returns>
    public IReadOnlyList<Fundstelle> Fundstellen(IReadOnlyList<Spiel> spiele) =>
        Referenzbewertung.Fundstellen(Staffel with { BestehenderSpielplan = spiele }, Optionen);

    /// <summary>Meldungen aller Mannschaften zu einer Kostenart (Einzelheiten eines Kriteriums in der Qualitätsansicht).</summary>
    /// <param name="spiele">Spiele des Plans.</param>
    /// <param name="art">Kostenart.</param>
    /// <returns>Je Mannschaft ihre Meldungen.</returns>
    public IReadOnlyList<Mannschaftsmeldungen> MeldungenJeMannschaft(IReadOnlyList<Spiel> spiele, MannschaftsKostenart art) =>
        Referenzbewertung.MeldungenJeMannschaft(Staffel with { BestehenderSpielplan = spiele }, Optionen, art);

    /// <summary>Verstöße gegen „vereinsinterne Spiele am Anfang“ je Mannschaft (für die Qualitätsansicht).</summary>
    /// <param name="spiele">Spiele des Plans.</param>
    /// <returns>Je betroffene Mannschaft ihre Spiele gegen fremde Vereine vor einem vereinsinternen Spiel.</returns>
    public IReadOnlyList<Mannschaftsmeldungen> VereinsinterneMeldungen(IReadOnlyList<Spiel> spiele) =>
        Referenzbewertung.VereinsinterneMeldungen(Staffel with { BestehenderSpielplan = spiele }, Optionen);

    /// <summary>
    /// Verstöße der Kriterien, die im Original nur Kosten haben: bei der Spielverteilung je Mannschaft die zu langen Pausen, bei
    /// den Spieltagen die zu langen bzw. überlappenden (für die Qualitätsansicht).
    /// </summary>
    /// <param name="spiele">Spiele des Plans.</param>
    /// <returns>Die Bewertung mit den Meldungen.</returns>
    public Zusatzverstoesse? Zusatzverstoesse(IReadOnlyList<Spiel> spiele) => Bewerten(spiele).Zusatz;

    /// <summary>Meldungen zu harten Fehlern vor dem Export (Original <c>getHardErrorMessages</c>).</summary>
    /// <param name="spiele">Spiele des Plans.</param>
    /// <returns>Die Meldungen; leer, wenn der Plan keine harten Fehler hat.</returns>
    public IReadOnlyList<string> HarteFehler(IReadOnlyList<Spiel> spiele)
    {
        Planbewertung bewertung = Bewerten(spiele);
        var meldungen = new List<string>();
        Hinzufuegen(meldungen, bewertung.NichtTerminiert, "Spiel(e) ohne Termin");
        Hinzufuegen(meldungen, bewertung.UngueltigeSpiele, "Spiel(e) mit ungültigem Termin");
        Hinzufuegen(meldungen, bewertung.SpieleAnSpielfreienTagen, "Spiel(e) an spielfreien Tagen");
        return meldungen;
    }

    /// <summary>
    /// Exportiert einen Plan als click-TT-Datei der Staffel mit dem Plan als bestehendem Spielplan, etwa zur Bewertung im
    /// Meinl-Generator (Peter, 22.12.2026). Nur für click-TT-Dateien.
    /// </summary>
    /// <param name="pfad">Zieldatei.</param>
    /// <param name="spiele">Spiele des Plans.</param>
    /// <exception cref="InvalidOperationException">Die Staffel ist keine click-TT-Datei.</exception>
    public void XmlExportieren(string pfad, IReadOnlyList<Spiel> spiele)
    {
        ArgumentNullException.ThrowIfNull(spiele);
        if (!IstClickTtDatei)
        {
            throw new InvalidOperationException("Nur click-TT-Dateien lassen sich als XML exportieren.");
        }

        ClickTtPlanexport.Schreiben(Pfad, pfad, spiele.Select(s => (s.Zeitpunkt, s.Heim, s.Gast)));
    }

    /// <summary>Exportiert einen Plan als CSV für den Import in click-TT (Windows-1252, wie das Original).</summary>
    /// <param name="pfad">Zieldatei.</param>
    /// <param name="spiele">Spiele des Plans.</param>
    public void CsvExportieren(string pfad, IReadOnlyList<Spiel> spiele)
    {
        var lokale = new Spiellokale(stand, Optionen.Rundenplanung == Rundenplanung.Halbrunde);
        CsvSchreiben(pfad, spiele, s => lokale.Ermitteln(s.Zeitpunkt, s.Heim, s.Gast));
    }

    /// <summary>
    /// Exportiert einen Plan mit Kompaktspieltagen als CSV für click-TT (nicht im Original): Spiele des Ausrichters erhalten
    /// das Spiellokal seines Heimtermins an diesem Tag (sonst sein Standardlokal, ohne Eintrag „1“ wie in der Planung); Spiele anderer Heimmannschaften bleiben
    /// leer – ihre Halle ist die des Ausrichters, und click-TT kennt im Import nur die Nummern der Hallen des Heimvereins.
    /// </summary>
    /// <param name="pfad">Zieldatei.</param>
    /// <param name="spiele">Spiele des Plans.</param>
    /// <param name="spieltage">Die Kompaktspieltage des Plans (mit den Spielen, deren Halle verlegt wird).</param>
    public void KompaktCsvExportieren(string pfad, IReadOnlyList<Spiel> spiele, IReadOnlyList<Kompaktspieltag> spieltage)
    {
        ArgumentNullException.ThrowIfNull(spieltage);
        var verlegt = spieltage.SelectMany(t => t.HalleVerlegen).Select(s => (s.Zeitpunkt, s.Heim, s.Gast)).ToHashSet();

        // Ist der Ausrichter nicht eindeutig, bleibt ein Spiel ohne eingetragenes Lokal leer.
        var beimAusrichter = spieltage.SelectMany(t => t.Spiele.Where(s => s.Heim == t.Ausrichter)).Select(s => (s.Zeitpunkt, s.Heim, s.Gast)).ToHashSet();
        var lokale = new Spiellokale(stand, Optionen.Rundenplanung == Rundenplanung.Halbrunde);
        CsvSchreiben(pfad, spiele, Lokal);

        string Lokal(Spiel s)
        {
            var spiel = (s.Zeitpunkt, s.Heim, s.Gast);
            if (s.Zeitpunkt is not DateTime z || verlegt.Contains(spiel))
            {
                return string.Empty;
            }

            string eingetragen = lokale.AmTag(DateOnly.FromDateTime(z), s.Heim);
            return eingetragen.Length == 0 && beimAusrichter.Contains(spiel) ? "1" : eingetragen;
        }
    }

    private static bool Gleich(Berechnungsoptionen a, Berechnungsoptionen b) =>
        OptionenDatei.ErzeugenBytes(a).AsSpan().SequenceEqual(OptionenDatei.ErzeugenBytes(b));

    private static Berechnungsoptionen MitStandardabstaenden(Berechnungsoptionen optionen) => optionen with
    {
        Mindestabstand = Berechnungsoptionen.Standard.Mindestabstand,
        WochenendeDazwischen = Berechnungsoptionen.Standard.WochenendeDazwischen,
        MindestpauseHeimAuswaerts = Berechnungsoptionen.Standard.MindestpauseHeimAuswaerts,
    };

    private static void Hinzufuegen(List<string> meldungen, double kosten, string text)
    {
        int anzahl = (int)Math.Round(kosten / KostenJeHartemFehler);
        if (anzahl > 0)
        {
            meldungen.Add($"{anzahl} {text}");
        }
    }

    private static void Zusammenfuehren(string quelle, string ziel)
    {
        Directory.CreateDirectory(ziel);
        foreach (string datei in Directory.EnumerateFiles(quelle).Where(d => !File.Exists(Path.Combine(ziel, Path.GetFileName(d)))))
        {
            File.Copy(datei, Path.Combine(ziel, Path.GetFileName(datei)));
        }

        foreach (string ordner in Directory.EnumerateDirectories(quelle))
        {
            Zusammenfuehren(ordner, Path.Combine(ziel, Path.GetFileName(ordner)));
        }
    }

    /// <summary>Kopiert Optionen und gemerkte Pläne (nur Dateien der obersten Ebene) in einen neuen Staffelordner.</summary>
    /// <param name="quelle">Staffelordner des Originals.</param>
    /// <param name="ziel">Neuer Staffelordner.</param>
    /// <returns>Der Quellordner, wenn kopiert wurde; sonst <c>null</c>.</returns>
    private static string? Uebernehmen(string quelle, string ziel)
    {
        if (!Directory.Exists(quelle))
        {
            return null;
        }

        Directory.CreateDirectory(ziel);
        IEnumerable<string> dateien = Directory.EnumerateFiles(quelle).Where(d =>
            Path.GetFileName(d) == OptionenDatei.Dateiname || string.Equals(Path.GetExtension(d), ".xml", StringComparison.OrdinalIgnoreCase));
        foreach (string datei in dateien)
        {
            File.Copy(datei, Path.Combine(ziel, Path.GetFileName(datei)), overwrite: false);
        }

        return quelle;
    }

    private void PruefenGehoertZurStaffel(GemerkterPlanEintrag eintrag)
    {
        ArgumentNullException.ThrowIfNull(eintrag);
        if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(eintrag.Pfad)), Path.GetFullPath(Staffelordner), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Der Plan gehört nicht zu dieser Staffel.", nameof(eintrag));
        }
    }

    /// <summary>Setzt die vom Klassennamen vorgegebene Halbrunde in die Optionen ein.</summary>
    /// <summary>Die Staffel zu den Daten; im normalen Modus ohne den bestehenden Spielplan (die ganze Runde wird neu geplant).</summary>
    private Staffel Abbilden(DatenKnoten daten)
    {
        Staffel staffel = StaffelAbbildung.AusPlanDaten(daten);
        return NurImSpeicher ? staffel with { BestehenderSpielplan = [] } : staffel;
    }

    /// <summary>
    /// Die Optionen ohne das, was nur das Verbandsprofil vorgibt (weggelassene Kostenarten, Abstände): So stehen sie in der Datei,
    /// sonst gälten sie nach einem Wechsel des Profils weiter.
    /// </summary>
    private Berechnungsoptionen OhneProfil(Berechnungsoptionen optionen)
    {
        Berechnungsoptionen ohne = optionen with { JeKostenart = [.. optionen.JeKostenart.Select((g, i) => g == Gewichtung.NichtBeruecksichtigen && sitzungOhne.Contains((MannschaftsKostenart)i) ? Gewichtung.Normal : g)] };
        return sitzungsabstaende == (optionen.Mindestabstand, optionen.WochenendeDazwischen, optionen.MindestpauseHeimAuswaerts) ? MitStandardabstaenden(ohne) : ohne;
    }

    private Berechnungsoptionen MitHalbrunde(Berechnungsoptionen optionen) =>
        VorgegebeneRundenplanung is Rundenplanung runde ? optionen with { Rundenplanung = runde } : optionen;

    private void CsvSchreiben(string pfad, IReadOnlyList<Spiel> spiele, Func<Spiel, string> lokal)
    {
        ArgumentException.ThrowIfNullOrEmpty(pfad);
        ArgumentNullException.ThrowIfNull(spiele);
        bool halbrunde = Optionen.Rundenplanung == Rundenplanung.Halbrunde;
        DateTime beginn = (Staffel.Beginn ?? DateOnly.FromDateTime(DelphiKompatibel.DelphiNull)).ToDateTime(TimeOnly.MinValue);
        DateTime rueckrunde = (Staffel.Rueckrundenbeginn ?? DateOnly.FromDateTime(DelphiKompatibel.DelphiNull)).ToDateTime(TimeOnly.MinValue);
        var optionen = new CsvExportOptionen(beginn, rueckrunde, halbrunde, Rundenpruefung.Erzeugen(Staffel, Optionen));
        ClickTtCsvExport.Schreiben(
            pfad,
            spiele.Select(s => new CsvSpiel(s.Zeitpunkt, s.Heim, s.Gast, lokal(s))),
            Staffel.Mannschaften.Select(m => new CsvMannschaft(m.Name, m.VereinsId, m.Id)),
            optionen);
    }

    /// <summary>
    /// Der unveränderte click-TT-Import, einmal gelesen und gemerkt, solange sich die Datei nicht ändert: Vorher las jede Arbeitskopie
    /// (auch jede Eingabe im Raster der Kompaktspieltage) die ganze XML-Datei neu. Nur lesen; Arbeitskopien bekommen eine Kopie.
    /// </summary>
    private DatenKnoten Import()
    {
        DateTime geaendert = File.GetLastWriteTimeUtc(Pfad);
        lock (importSperre)
        {
            if (import is not { } i || i.Geaendert != geaendert)
            {
                import = (geaendert, ClickTtNachPlanDaten.Laden(Pfad));
            }

            return import.Value.Knoten;
        }
    }
}
