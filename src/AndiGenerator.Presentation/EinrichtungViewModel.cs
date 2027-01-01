// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Einrichtungsseite nach dem Öffnen einer Staffel: alle Rückfragen des Originals (gespeicherte Einstellungen,
/// Rundenplanung, Erststart-Assistent <c>TDialogFirstStart</c>) auf einer Seite statt in einzelnen Fenstern. Links die
/// Punkte als Checkliste in beliebiger Reihenfolge, rechts der gewählte Punkt. Übersprungene oder beim Abschließen
/// offene Punkte ändern nichts – wie „Nein“ bzw. das Schließen des Assistenten im Original.
/// </summary>
public sealed class EinrichtungViewModel : ObservableObject
{
    private readonly Func<Einrichtungsschritt, Task<bool>> uebernehmen;
    private readonly Func<Einrichtungsschritt, DatenDialogViewModel?> seiteErzeugen;
    private readonly Func<Task> abschliessen;
    private readonly Func<Task> abbrechen;
    private Einrichtungsschritt aktiv;
    private string meldung = string.Empty;

    /// <summary>Initialisiert die Seite.</summary>
    /// <param name="titel">Überschrift, z. B. „4. Kreisklasse Gruppe A einrichten“.</param>
    /// <param name="schritte">Die Punkte in ihrer Reihenfolge (mindestens einer).</param>
    /// <param name="uebernehmen">Übernimmt einen Punkt; <c>false</c>, wenn er nicht übernommen werden konnte.</param>
    /// <param name="seiteErzeugen">Erzeugt die eingebettete Seite eines Datenpunkts mit dem aktuellen Stand der Daten.</param>
    /// <param name="abschliessen">Schließt die Seite; generiert wird danach erst mit „Generierung starten“.</param>
    /// <param name="abbrechen">Bricht die Einrichtung ab und schließt die Staffel (schon übernommene Punkte bleiben gespeichert).</param>
    public EinrichtungViewModel(
        string titel,
        IReadOnlyList<Einrichtungsschritt> schritte,
        Func<Einrichtungsschritt, Task<bool>> uebernehmen,
        Func<Einrichtungsschritt, DatenDialogViewModel?> seiteErzeugen,
        Func<Task> abschliessen,
        Func<Task> abbrechen)
    {
        ArgumentNullException.ThrowIfNull(schritte);
        ArgumentOutOfRangeException.ThrowIfZero(schritte.Count);
        ArgumentNullException.ThrowIfNull(uebernehmen);
        ArgumentNullException.ThrowIfNull(seiteErzeugen);
        ArgumentNullException.ThrowIfNull(abschliessen);
        ArgumentNullException.ThrowIfNull(abbrechen);
        Titel = titel;
        Schritte = schritte;
        this.uebernehmen = uebernehmen;
        this.seiteErzeugen = seiteErzeugen;
        this.abschliessen = abschliessen;
        this.abbrechen = abbrechen;
        foreach (Einrichtungsschritt schritt in schritte)
        {
            schritt.Gewaehlt += (_, _) => Aktiv = schritt;
            schritt.VerbandGeaendert += (_, _) => FortschrittMelden();
        }

        aktiv = schritte.FirstOrDefault(s => s.Zustand == Schrittzustand.Offen && !s.IstFreiwillig) ?? schritte[0];
        Zeigen(aktiv);
        UebernehmenCommand = new AsyncRelayCommand(UebernehmenAsync);
        UeberspringenCommand = new RelayCommand(Ueberspringen, () => Aktiv.IstUeberspringbar);
        AbschliessenCommand = new AsyncRelayCommand(AbschliessenAsync);
        AbbrechenCommand = new AsyncRelayCommand(() => this.abbrechen());
        FruehereCommand = new AsyncRelayCommand(FruehereAsync);
    }

    /// <summary>Holt die Überschrift.</summary>
    public string Titel { get; }

    /// <summary>Holt die Punkte.</summary>
    public IReadOnlyList<Einrichtungsschritt> Schritte { get; }

    /// <summary>Holt den Punkt „Verbandsprofil“, oder <c>null</c>, wenn es ihn nicht gibt.</summary>
    public Einrichtungsschritt? Profil => Schritte.FirstOrDefault(s => s.HatVerbaende);

    /// <summary>Holt oder setzt den gezeigten Punkt.</summary>
    public Einrichtungsschritt Aktiv
    {
        get => aktiv;
        set
        {
            if (ReferenceEquals(value, aktiv))
            {
                return;
            }

            aktiv.IstAktiv = false;
            aktiv.Seite = null;
            SetProperty(ref aktiv, value);
            Zeigen(value);
            Meldung = string.Empty;
            OnPropertyChanged(nameof(UebernehmenText));
            UeberspringenCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Holt die Beschriftung des Übernehmen-Knopfs.</summary>
    public string UebernehmenText => (Aktiv.IstHinweis, Aktiv.IstEntscheidung) switch
    {
        (true, _) => "Weiter",
        (_, true) => "Auswahl übernehmen",
        _ => "Übernehmen und weiter",
    };

    /// <summary>Holt den Fortschritt als Text, z. B. „2 von 6 Punkten erledigt“.</summary>
    public string FortschrittText => string.Create(CultureInfo.InvariantCulture, $"{Bearbeitet} von {Noetige} Punkten erledigt");

    /// <summary>Holt den Fortschritt als Anteil (0 … 100) für den Balken.</summary>
    public double Fortschritt => Noetige == 0 ? 100 : 100.0 * Bearbeitet / Noetige;

    /// <summary>Holt eine Meldung, wenn ein Punkt nicht übernommen werden konnte (z. B. ungültige Eingaben).</summary>
    public string Meldung
    {
        get => meldung;
        internal set
        {
            if (SetProperty(ref meldung, value))
            {
                OnPropertyChanged(nameof(HatMeldung));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob eine Meldung angezeigt wird.</summary>
    public bool HatMeldung => Meldung.Length > 0;

    /// <summary>Holt den Befehl „Übernehmen und weiter“.</summary>
    public IAsyncRelayCommand UebernehmenCommand { get; }

    /// <summary>Holt den Befehl „Überspringen“.</summary>
    public IRelayCommand UeberspringenCommand { get; }

    /// <summary>
    /// Holt den Befehl „Abschließen“: Bei offenen Entscheidungen gilt die angeklickte Wahl, alle übrigen offenen Punkte
    /// bleiben unverändert.
    /// </summary>
    public IAsyncRelayCommand AbschliessenCommand { get; }

    /// <summary>Holt den Befehl „Abbrechen“: schließt die Staffel; schon übernommene Punkte bleiben gespeichert.</summary>
    public IAsyncRelayCommand AbbrechenCommand { get; }

    /// <summary>Holt den Befehl „Frühere Pläne ansehen“: wie „Abschließen“, danach zeigt das Programm die Pläne früherer Läufe, statt zu rechnen.</summary>
    public IAsyncRelayCommand FruehereCommand { get; }

    /// <summary>Holt die Aufschrift dazu, z. B. „Frühere Pläne ansehen (3)“; leer, wenn es keine gibt.</summary>
    public string Fruehertext { get; init; } = string.Empty;

    /// <summary>Holt einen Wert, der angibt, ob es Pläne früherer Läufe gibt.</summary>
    public bool HatFruehere => Fruehertext.Length > 0;

    /// <summary>Holt einen Wert, der angibt, ob danach nicht gerechnet werden soll.</summary>
    public bool NurFruehere { get; private set; }

    private int Noetige => Schritte.Count(s => !s.IstFreiwillig);

    private int Bearbeitet => Schritte.Count(s => !s.IstFreiwillig && s.Zustand != Schrittzustand.Offen);

    /// <summary>
    /// Übernimmt alle offenen Entscheidungen mit ihrem Vorschlag (der vorgewählten bzw. ersten Möglichkeit) und schließt ab
    /// (normaler Modus: keine Einrichtung nach dem Öffnen). Punkte, die eine Eingabe brauchen, bleiben offen.
    /// </summary>
    /// <returns>Erledigt nach dem Abschließen.</returns>
    internal async Task VorschlaegeUebernehmenAsync()
    {
        foreach (Einrichtungsschritt schritt in Schritte.Where(s => s.IstEntscheidung && s.Zustand == Schrittzustand.Offen).ToList())
        {
            if (await uebernehmen(schritt))
            {
                Abhaken(schritt, Schrittzustand.Erledigt);
            }
        }

        await abschliessen();
    }

    private void Zeigen(Einrichtungsschritt schritt)
    {
        schritt.IstAktiv = true;
        if (!schritt.IstEntscheidung)
        {
            schritt.Seite = seiteErzeugen(schritt);
        }
    }

    private async Task UebernehmenAsync()
    {
        Einrichtungsschritt schritt = Aktiv;
        if (!await uebernehmen(schritt))
        {
            Meldung = schritt.Seite is { HatMeldung: true } seite ? seite.Meldung : "Der Punkt konnte nicht übernommen werden.";
            return;
        }

        // Ein Punkt mit mehreren Teilen (z. B. zwei Dateien) bleibt offen, bis alle erledigt sind.
        Abhaken(schritt, (schritt.IstVollstaendig?.Invoke() ?? true) ? Schrittzustand.Erledigt : Schrittzustand.Offen);
        UeberspringenCommand.NotifyCanExecuteChanged();
    }

    private async Task FruehereAsync()
    {
        NurFruehere = true;
        try
        {
            await AbschliessenAsync();
        }
        finally
        {
            // Ließ sich ein Punkt nicht übernehmen, gilt danach wieder „Abschließen“.
            NurFruehere = false;
        }
    }

    private async Task AbschliessenAsync()
    {
        if (Schritte.FirstOrDefault(s => s.FehltPflicht) is Einrichtungsschritt pflicht)
        {
            Aktiv = pflicht;
            Meldung = pflicht.Pflichthinweis.Length > 0 ? pflicht.Pflichthinweis : "Dieser Punkt muss erledigt werden.";
            return;
        }

        foreach (Einrichtungsschritt schritt in Schritte.Where(s => s.IstEntscheidung && s.IstGewaehlt && s.Zustand == Schrittzustand.Offen).ToList())
        {
            if (!await uebernehmen(schritt))
            {
                Aktiv = schritt;
                Meldung = "Der Punkt konnte nicht übernommen werden.";
                return;
            }

            Abhaken(schritt, Schrittzustand.Erledigt);
        }

        await abschliessen();
    }

    private void FortschrittMelden()
    {
        OnPropertyChanged(nameof(FortschrittText));
        OnPropertyChanged(nameof(Fortschritt));
    }

    private void Ueberspringen() => Abhaken(Aktiv, Schrittzustand.Uebersprungen);

    private void Abhaken(Einrichtungsschritt schritt, Schrittzustand zustand)
    {
        schritt.Zustand = zustand;
        FortschrittMelden();

        // Weiter zum nächsten offenen Punkt, zuerst nach dem aktuellen, dann von vorn.
        int index = Schritte.ToList().IndexOf(schritt);
        Einrichtungsschritt? naechster = Schritte.Skip(index + 1).Concat(Schritte.Take(index)).FirstOrDefault(s => s.Zustand == Schrittzustand.Offen && !s.IstFreiwillig);
        if (naechster is not null)
        {
            Aktiv = naechster;
        }
        else
        {
            // Alles bearbeitet: die eingebettete Seite zeigt den neuen Stand.
            Meldung = string.Empty;
            Zeigen(schritt);
        }
    }
}
