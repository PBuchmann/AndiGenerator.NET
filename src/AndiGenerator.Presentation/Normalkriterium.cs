// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Engine.Inseln;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Ein Kriterium auf der Seite „Planung“ des normalen Modus: Verstöße des besten Plans, was HiGHS als Untergrenze bewiesen hat,
/// das Ziel des Klassenleiters (Grenze je Kriterium) und der Stand vor seiner letzten Entscheidung. Die Zeile bleibt
/// während der Planung dieselbe; nur ihre Werte ändern sich (die Auswahl bleibt so erhalten).
/// </summary>
public sealed class Normalkriterium : ObservableObject
{
    private int anzahl;
    private int untergrenze;
    private int? vorher;
    private int maximum = 1;
    private string urteil = string.Empty;
    private bool bestmoeglich;
    private int? ziel;
    private string zielText = string.Empty;
    private bool zielErreicht;
    private bool kannVerbessern;
    private bool istGewaehlt;

    /// <summary>Initialisiert die Zeile.</summary>
    /// <param name="kriterium">Das Kriterium; <c>null</c> für die Spiele ohne gültigen Termin.</param>
    /// <param name="name">Der Name.</param>
    /// <param name="stufe">Die Stufe (Pflicht, Wünsche, Feinschliff).</param>
    /// <param name="aktionen">Wählen, Verbessern und Ziel aufheben (vom normalen Modus).</param>
    internal Normalkriterium(Kostenkriterium? kriterium, string name, Stufe stufe, (Action<Normalkriterium> Waehlen, Action<Normalkriterium> Verbessern, Action<Normalkriterium> ZielAufheben) aktionen)
    {
        Kriterium = kriterium;
        Name = name;
        Stufe = stufe;
        WaehlenCommand = new RelayCommand(() => aktionen.Waehlen(this));
        VerbessernCommand = new RelayCommand(() => aktionen.Verbessern(this), () => KannVerbessern);
        ZielAufhebenCommand = new RelayCommand(() => aktionen.ZielAufheben(this), () => HatZiel);
    }

    /// <summary>Holt das Kriterium; <c>null</c> für die Spiele ohne gültigen Termin.</summary>
    public Kostenkriterium? Kriterium { get; }

    /// <summary>Holt den Namen.</summary>
    public string Name { get; }

    /// <summary>Holt die Stufe.</summary>
    public Stufe Stufe { get; }

    /// <summary>Holt die Verstöße des besten Plans.</summary>
    public int Anzahl
    {
        get => anzahl;
        internal set
        {
            if (SetProperty(ref anzahl, value))
            {
                OnPropertyChanged(nameof(AnzahlText));
            }
        }
    }

    /// <summary>Holt die Verstöße als Text.</summary>
    public string AnzahlText => Anzahl.ToString(CultureInfo.InvariantCulture);

    /// <summary>Holt die bewiesene Untergrenze (höchstens <see cref="Anzahl"/>; 0, wenn unbekannt).</summary>
    public int Untergrenze
    {
        get => untergrenze;
        internal set => SetProperty(ref untergrenze, value);
    }

    /// <summary>Holt die Verstöße vor der letzten Entscheidung des Klassenleiters (Strich im Balken), oder <c>null</c>.</summary>
    public int? Vorher
    {
        get => vorher;
        internal set => SetProperty(ref vorher, value);
    }

    /// <summary>Holt die Länge des längsten Balkens der Stufe.</summary>
    public int Maximum
    {
        get => maximum;
        internal set => SetProperty(ref maximum, value);
    }

    /// <summary>Holt das Urteil, z. B. „besser geht es nicht“ oder „mindestens 2 möglich“.</summary>
    public string Urteil
    {
        get => urteil;
        internal set => SetProperty(ref urteil, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob das Kriterium bestmöglich ist (grüne Marke).</summary>
    public bool Bestmoeglich
    {
        get => bestmoeglich;
        internal set => SetProperty(ref bestmoeglich, value);
    }

    /// <summary>Holt das Ziel des Klassenleiters (höchstens so viele Verstöße), oder <c>null</c>.</summary>
    public int? Ziel
    {
        get => ziel;
        internal set
        {
            if (SetProperty(ref ziel, value))
            {
                OnPropertyChanged(nameof(HatZiel));
                ZielAufhebenCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es ein <see cref="Ziel"/> gibt.</summary>
    public bool HatZiel => Ziel is not null;

    /// <summary>Holt das Ziel als Text, z. B. „Ziel: höchstens 3 – erreicht“.</summary>
    public string ZielText
    {
        get => zielText;
        internal set => SetProperty(ref zielText, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob der Plan das Ziel einhält.</summary>
    public bool ZielErreicht
    {
        get => zielErreicht;
        internal set => SetProperty(ref zielErreicht, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob sich das Kriterium noch verbessern lässt (Knopf „Verbessern“).</summary>
    public bool KannVerbessern
    {
        get => kannVerbessern;
        internal set
        {
            if (SetProperty(ref kannVerbessern, value))
            {
                VerbessernCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob die Zeile gewählt ist (Einzelheiten rechts).</summary>
    public bool IstGewaehlt
    {
        get => istGewaehlt;
        internal set => SetProperty(ref istGewaehlt, value);
    }

    /// <summary>Holt den Befehl, der die Zeile wählt (Einzelheiten rechts).</summary>
    public IRelayCommand WaehlenCommand { get; }

    /// <summary>Holt den Befehl „Verbessern“: setzt ein engeres Ziel für das Kriterium.</summary>
    public IRelayCommand VerbessernCommand { get; }

    /// <summary>Holt den Befehl „Ziel aufheben“.</summary>
    public IRelayCommand ZielAufhebenCommand { get; }

    /// <summary>Holt den Schlüssel der Zeile (Kriterium bzw. „ohne Termin“).</summary>
    internal string Schluessel => Kriterium?.ToString() ?? "OhneTermin";
}
