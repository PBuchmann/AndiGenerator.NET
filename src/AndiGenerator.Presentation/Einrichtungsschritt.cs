// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Engine.Referenz;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Ein Punkt der Einrichtungsseite: entweder eine Entscheidung (Verbandsprofil, gespeicherte Einstellungen, Rundenplanung) mit
/// wählbaren Optionen oder ein Punkt des Erststart-Assistenten mit eingebetteter Seite der Spielplandaten.
/// </summary>
public sealed class Einrichtungsschritt : ObservableObject
{
    private Schrittzustand zustand;
    private bool istAktiv;
    private int auswahl;
    private DatenDialogViewModel? seite;
    private Verband? verband;
    private bool paralleleBeachten;
    private bool paralleleWaehlbar;
    private IReadOnlyList<Wunschbefund> wunschbefunde = [];

    /// <summary>Initialisiert eine Entscheidung.</summary>
    /// <param name="nummer">Laufende Nummer ab 1.</param>
    /// <param name="titel">Titel in der Liste.</param>
    /// <param name="text">Erklärung bzw. Frage.</param>
    /// <param name="details">Aufzählung unter dem Text, z. B. die gespeicherten Einstellungen.</param>
    /// <param name="optionen">Die Wahlmöglichkeiten; die erste ist vorgewählt.</param>
    public Einrichtungsschritt(int nummer, string titel, string text, IReadOnlyList<string> details, IReadOnlyList<Einrichtungsoption> optionen)
    {
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(optionen);
        Nummer = nummer;
        Titel = titel;
        Text = text;
        Details = Detailzeile.Aus(details);
        Optionen = optionen;
        WaehlenCommand = new RelayCommand(() => Gewaehlt?.Invoke(this, EventArgs.Empty));
    }

    /// <summary>Initialisiert einen Punkt des Erststart-Assistenten.</summary>
    /// <param name="nummer">Laufende Nummer ab 1.</param>
    /// <param name="hinweis">Der Hinweis des Originals.</param>
    public Einrichtungsschritt(int nummer, Erststarthinweis hinweis)
        : this(nummer, hinweis.Titel, hinweis.Text, [], [])
    {
        Punkt = hinweis.Punkt;
    }

    /// <summary>Tritt ein, wenn der Schritt in der Liste angeklickt wird.</summary>
    public event EventHandler? Gewaehlt;

    /// <summary>Tritt ein, wenn beim Punkt „Verbandsprofil“ ein anderer Verband gewählt wird.</summary>
    public event EventHandler? VerbandGeaendert;

    /// <summary>Holt die laufende Nummer.</summary>
    public int Nummer { get; internal set; }

    /// <summary>Holt den Titel.</summary>
    public string Titel { get; }

    /// <summary>Holt die Erklärung bzw. Frage.</summary>
    public string Text { get; private set; }

    /// <summary>Holt die Verbände der Auswahlliste (nur beim Punkt „Verbandsprofil“, sonst leer).</summary>
    public IReadOnlyList<Verband> Verbaende { get; init; } = [];

    /// <summary>Holt einen Wert, der angibt, ob der Schritt eine Auswahlliste der Verbände hat.</summary>
    public bool HatVerbaende => Verbaende.Count > 0;

    /// <summary>
    /// Holt oder setzt einen Wert, der angibt, ob ein guter Plan gesucht wird statt eines mit der Wertung des Meinl-Generators (nur beim
    /// Punkt „Verbandsprofil“; Peter, 28.12.2026).
    /// </summary>
    public bool ParalleleBeachten
    {
        get => paralleleBeachten;
        set => SetProperty(ref paralleleBeachten, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob sich das wählen lässt.</summary>
    public bool ParalleleWaehlbar
    {
        get => paralleleWaehlbar;
        internal set => SetProperty(ref paralleleWaehlbar, value);
    }

    /// <summary>Holt oder setzt den gewählten Verband (nur beim Punkt „Verbandsprofil“).</summary>
    public Verband? GewaehlterVerband
    {
        get => verband;
        set
        {
            if (value is not null && SetProperty(ref verband, value))
            {
                VerbandGeaendert?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>
    /// Holt einen Wert, der angibt, ob der Schritt freiwillig ist (Peter, 26.12.2026): Er steht zum Nachsehen in der Liste, zählt aber
    /// nicht zum Fortschritt, und es geht nicht von selbst zu ihm weiter.
    /// </summary>
    public bool IstFreiwillig { get; init; }

    /// <summary>Holt, was bei den gemeldeten Wünschen auffällt (nur auf der Hinweisseite „Wünsche der Vereine“, sonst leer).</summary>
    public IReadOnlyList<Wunschbefund> Wunschbefunde
    {
        get => wunschbefunde;
        internal set => SetProperty(ref wunschbefunde, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob der Schritt nur zum Lesen ist (Peter, 26.12.2026: die Seite „Wünsche der Vereine“).</summary>
    public bool IstHinweis { get; init; }

    /// <summary>Holt die Aufzählung unter dem Text.</summary>
    public IReadOnlyList<Detailzeile> Details { get; private set; }

    /// <summary>Holt einen Wert, der angibt, ob es eine Aufzählung gibt.</summary>
    public bool HatDetails => Details.Count > 0;

    /// <summary>Holt die Wahlmöglichkeiten einer Entscheidung (leer bei Datenpunkten).</summary>
    public IReadOnlyList<Einrichtungsoption> Optionen { get; private set; }

    /// <summary>Holt einen Wert, der angibt, ob es Karten zur Auswahl gibt.</summary>
    public bool HatOptionen => Optionen.Count > 0;

    /// <summary>Holt einen Wert, der angibt, ob der Schritt eine Entscheidung ist.</summary>
    public bool IstEntscheidung => HatOptionen || HatVerbaende;

    /// <summary>Holt einen Wert, der angibt, ob sich der Schritt überspringen lässt (nicht das Verbandsprofil: Eines gilt immer).</summary>
    public bool IstUeberspringbar => !HatVerbaende && !IstHinweis && !FehltPflicht;

    /// <summary>
    /// Holt oder setzt, ob ein Punkt nach dem Übernehmen vollständig erledigt ist (z. B. erst, wenn beide Dateien geladen
    /// sind); ohne Angabe ist er es immer.
    /// </summary>
    public Func<bool>? IstVollstaendig { get; init; }

    /// <summary>
    /// Holt oder setzt die Prüfung eines Pflichtpunkts (nicht im Original): Solange sie <c>false</c> liefert, lässt sich der
    /// Punkt nicht überspringen und die Einrichtung nicht abschließen; ohne Angabe ist der Punkt freiwillig.
    /// </summary>
    public Func<bool>? IstPflichtErfuellt { get; init; }

    /// <summary>Holt oder setzt die Meldung, wenn ein Pflichtpunkt noch fehlt.</summary>
    public string Pflichthinweis { get; init; } = string.Empty;

    /// <summary>Holt einen Wert, der angibt, ob der Punkt erledigt sein muss und es noch nicht ist.</summary>
    public bool FehltPflicht => !(IstPflichtErfuellt?.Invoke() ?? true);

    /// <summary>Holt den Punkt des Erststart-Assistenten oder <c>null</c> bei Entscheidungen.</summary>
    public Erststartpunkt? Punkt { get; }

    /// <summary>Holt oder setzt die gewählte Option (Index).</summary>
    public int Auswahl
    {
        get => auswahl;
        set
        {
            if (SetProperty(ref auswahl, value < 0 ? 0 : value))
            {
                IstGewaehlt = true;
            }
        }
    }

    /// <summary>
    /// Holt einen Wert, der angibt, ob der Anwender bei dieser Entscheidung eine andere Wahl angeklickt hat; sie gilt dann
    /// auch beim Abschließen, ohne dass „Auswahl übernehmen“ gedrückt wurde.
    /// </summary>
    public bool IstGewaehlt { get; private set; }

    /// <summary>Holt die eingebettete Seite der Spielplandaten (nur Datenpunkte, solange der Schritt gewählt ist).</summary>
    public DatenDialogViewModel? Seite
    {
        get => seite;
        internal set => SetProperty(ref seite, value);
    }

    /// <summary>Holt den Stand.</summary>
    public Schrittzustand Zustand
    {
        get => zustand;
        internal set
        {
            if (SetProperty(ref zustand, value))
            {
                Anzeigeaendern();
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob der Schritt gerade gezeigt wird.</summary>
    public bool IstAktiv
    {
        get => istAktiv;
        internal set
        {
            if (SetProperty(ref istAktiv, value))
            {
                Anzeigeaendern();
            }
        }
    }

    /// <summary>Holt den Stand als Text, z. B. „jetzt dran“ oder „erledigt“.</summary>
    public string Status => (Zustand, IstAktiv) switch
    {
        (Schrittzustand.Erledigt, _) => IstHinweis ? "gelesen" : "erledigt",
        (Schrittzustand.Uebersprungen, _) => "übersprungen",
        (_, true) => "jetzt dran",
        _ when IstFreiwillig => "freiwillig",
        _ => "offen",
    };

    /// <summary>Holt die Marke im Kreis: Haken, Strich oder die Nummer.</summary>
    public string Marke => Zustand switch
    {
        Schrittzustand.Erledigt => "✓",
        Schrittzustand.Uebersprungen => "–",
        _ => Nummer.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>Holt einen Wert, der angibt, ob der Schritt erledigt ist (grüne Marke).</summary>
    public bool IstErledigt => Zustand == Schrittzustand.Erledigt;

    /// <summary>Holt den Befehl, der den Schritt zeigt.</summary>
    public IRelayCommand WaehlenCommand { get; }

    /// <summary>
    /// Wählt eine Option vor, als hätte der Anwender sie angeklickt: Sie gilt auch beim Abschließen, ohne dass „Auswahl
    /// übernehmen“ gedrückt wurde (z. B. „Mit Kompaktspieltagen planen“ bei einer erkannten Kompaktklasse).
    /// </summary>
    /// <param name="index">Die Option.</param>
    public void Vorwaehlen(int index)
    {
        Auswahl = index;
        IstGewaehlt = true;
    }

    /// <summary>Ersetzt Erklärung, Aufzählung und Wahlmöglichkeiten (Punkt „Verbandsprofil“ nach der Wahl eines anderen Verbands).</summary>
    /// <param name="text">Die Erklärung.</param>
    /// <param name="details">Die Aufzählung.</param>
    /// <param name="optionen">Die Wahlmöglichkeiten; die erste ist vorgewählt, wenn es andere als bisher sind.</param>
    internal void Neufassen(string text, IReadOnlyList<string> details, IReadOnlyList<Einrichtungsoption> optionen)
    {
        Text = text;
        Details = Detailzeile.Aus(details);
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(Details));
        OnPropertyChanged(nameof(HatDetails));
        if (!optionen.SequenceEqual(Optionen))
        {
            Optionen = optionen;
            OnPropertyChanged(nameof(Optionen));
            OnPropertyChanged(nameof(HatOptionen));
            auswahl = 0;
            OnPropertyChanged(nameof(Auswahl));
        }
    }

    private void Anzeigeaendern()
    {
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Marke));
        OnPropertyChanged(nameof(IstErledigt));
    }
}
