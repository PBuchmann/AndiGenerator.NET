// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Engine.Inseln;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Klassenstufe = AndiGenerator.Engine.Inseln.Stufe;

namespace AndiGenerator.Presentation;

/// <summary>
/// Zeile der Qualitätsansicht. Im Automodus lassen sich Kriterien (außer den harten Fehlern A1) einer anderen Stufe
/// zuordnen und innerhalb ihrer Stufe verschieben – mit Knöpfen oder durch Ziehen; die Werte werden bei jedem besseren
/// Plan erneuert.
/// </summary>
public sealed class Qualitaetszeile : ObservableObject
{
    private readonly Zeilenbearbeitung? bearbeitung;
    private string verstoesse = string.Empty;
    private string kosten = string.Empty;
    private Qualitaetszustand zustand;
    private bool istGewaehlt;
    private string bestmoeglich = string.Empty;
    private bool bestmoeglichErreicht;
    private bool bestmoeglichRechnet;
    private Stufenkopf? kopf;
    private string ablehnung = string.Empty;
    private string grenze = string.Empty;
    private bool ueberGrenze;
    private string punkte = string.Empty;
    private string punkteHinweis = string.Empty;

    /// <summary>Initialisiert die Zeile; Verstöße, Kosten und Zustand werden danach gesetzt.</summary>
    /// <param name="stufe">Stufe mit Nummer, z. B. <c>A2</c>.</param>
    /// <param name="name">Kriterium.</param>
    /// <param name="kriterium">Das einstufbare Kriterium; <c>null</c> bei den harten Fehlern.</param>
    /// <param name="bearbeitung">Einstufen und Verschieben; <c>null</c> = nicht bearbeitbar (z. B. außerhalb des Automodus).</param>
    /// <param name="gezogen">Die Zeile wird gerade gezogen (Vorschau).</param>
    /// <param name="nurCGrund">Warum das Kriterium in C bleibt (HiGHS kennt es für diese Staffel nicht); leer = darf nach A oder B.</param>
    internal Qualitaetszeile(string stufe, string name, Kostenkriterium? kriterium = null, Zeilenbearbeitung? bearbeitung = null, bool gezogen = false, string nurCGrund = "")
    {
        Stufe = stufe;
        Name = name;
        Kriterium = kriterium;
        IstGezogen = gezogen;
        NurCGrund = nurCGrund ?? string.Empty;
        this.bearbeitung = kriterium is null ? null : bearbeitung;
        EinstufenACommand = new RelayCommand(() => Einstufen(Klassenstufe.A), () => KannAB && Klasse != "A");
        EinstufenBCommand = new RelayCommand(() => Einstufen(Klassenstufe.B), () => KannAB && Klasse != "B");
        EinstufenCCommand = new RelayCommand(() => Einstufen(Klassenstufe.C), () => IstEinstufbar && Klasse != "C" && (!VierStufen || HatAnzahl));
        EinstufenDCommand = new RelayCommand(() => Einstufen(Klassenstufe.D), () => IstEinstufbar && VierStufen && Klasse != "D");
        WeglassenCommand = new RelayCommand(() => this.bearbeitung?.Weglassen?.Invoke(), () => this.bearbeitung?.Weglassen is not null);
        HochCommand = new RelayCommand(() => this.bearbeitung?.Hoch?.Invoke(), () => this.bearbeitung?.Hoch is not null);
        RunterCommand = new RelayCommand(() => this.bearbeitung?.Runter?.Invoke(), () => this.bearbeitung?.Runter is not null);
    }

    /// <summary>Holt die Stufe mit Nummer, z. B. <c>A2</c>.</summary>
    public string Stufe { get; }

    /// <summary>Holt das Kriterium.</summary>
    public string Name { get; }

    /// <summary>Holt das einstufbare Kriterium; <c>null</c> bei den harten Fehlern.</summary>
    public Kostenkriterium? Kriterium { get; }

    /// <summary>Holt einen Wert, der angibt, ob die Zeile eingestuft und verschoben werden kann (im Automodus, alle außer A1).</summary>
    public bool IstEinstufbar => bearbeitung is not null;

    /// <summary>Holt einen Wert, der angibt, ob die Zeile gerade gezogen wird (Vorschau beim Ablegen).</summary>
    public bool IstGezogen { get; }

    /// <summary>Holt die Stufe ohne Nummer (<c>A</c>, <c>B</c> oder <c>C</c>).</summary>
    public string Klasse => Stufe[..1];

    /// <summary>Holt einen Wert, der angibt, ob die Zeile in Stufe A steht.</summary>
    public bool IstA => Klasse == "A";

    /// <summary>Holt einen Wert, der angibt, ob die Zeile in Stufe B steht.</summary>
    public bool IstB => Klasse == "B";

    /// <summary>Holt einen Wert, der angibt, ob die Zeile in Stufe C steht.</summary>
    public bool IstC => Klasse == "C";

    /// <summary>Holt einen Wert, der angibt, ob die Zeile in Stufe D steht.</summary>
    public bool IstD => Klasse == "D";

    /// <summary>Holt einen Wert, der angibt, ob die Einteilung vier Stufen hat: Dann gibt es Stufe D, und statt der Reihenfolge zählen Punkte.</summary>
    public bool VierStufen { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob die Pfeile zum Verschieben gezeigt werden (drei Stufen).</summary>
    public bool HatPfeile => IstEinstufbar && !VierStufen;

    /// <summary>Holt einen Wert, der angibt, ob die Punkte geändert werden können (Stufen C und D).</summary>
    public bool HatPunktfeld => bearbeitung?.PunkteSetzen is not null;

    /// <summary>Holt einen Wert, der angibt, ob die Punkte nur gezeigt werden (Wertung wie Meinl).</summary>
    public bool ZeigtPunkte => !HatPunktfeld && punkte.Length > 0;

    /// <summary>Holt, was ein Verstoß derselben Mannschaft ab dem zweiten zählt, z. B. „+97 je weiterem“; sonst leer.</summary>
    public string PunkteHinweis
    {
        get => punkteHinweis;
        private set => SetProperty(ref punkteHinweis, value);
    }

    /// <summary>Holt oder setzt die Punkte je Verstoß; was keine Zahl von 1 bis 100 ist, stellt den alten Wert wieder her.</summary>
    public string Punkte
    {
        get => punkte;
        set
        {
            string eingabe = (value ?? string.Empty).Trim();
            if (eingabe == punkte)
            {
                return;
            }

            if (Kriterium is Kostenkriterium k && int.TryParse(eingabe, NumberStyles.None, CultureInfo.InvariantCulture, out int neu) && neu is >= 1 and <= Punktliste.Hoechstens)
            {
                punkte = neu.ToString(CultureInfo.InvariantCulture);
                bearbeitung?.PunkteSetzen?.Invoke(k, neu);
            }

            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Holt einen Wert, der angibt, ob das Kriterium in A oder B stehen darf (nicht bei den Spieltagen ohne Anzahl und nicht,
    /// wenn HiGHS es für diese Staffel nicht kennt – siehe <see cref="NurCGrund"/>).
    /// </summary>
    public bool KannAB => IstEinstufbar && HatAnzahl && NurCGrund.Length == 0;

    /// <summary>Holt, warum das Kriterium in C bleibt (HiGHS kennt es für diese Staffel nicht); leer, wenn es nach A oder B darf.</summary>
    public string NurCGrund { get; }

    /// <summary>Holt einen Wert, der angibt, ob das Kriterium in C bleiben muss (<see cref="NurCGrund"/>).</summary>
    public bool NurC => NurCGrund.Length > 0;

    /// <summary>Holt die Erklärung der Knöpfe A und B: die Stufe oder, wenn das Kriterium in C bleibt, der Grund.</summary>
    public string ErklaerungA => NurC ? NurCGrund : "Stufe A: muss eingehalten werden";

    /// <summary>Holt die Erklärung des Knopfs B (siehe <see cref="ErklaerungA"/>).</summary>
    public string ErklaerungB => NurC ? NurCGrund : "Stufe B: soll eingehalten werden";

    /// <summary>
    /// Holt beim Ziehen den Grund, warum die Zeile an der Stelle unter dem Zeiger nicht abgelegt werden kann (sie bleibt in C);
    /// leer, wenn sie dort hin darf.
    /// </summary>
    public string Ablehnung
    {
        get => ablehnung;
        internal set
        {
            if (SetProperty(ref ablehnung, value))
            {
                OnPropertyChanged(nameof(HatAblehnung));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob die Zeile beim Ziehen gerade abgelehnt wird.</summary>
    public bool HatAblehnung => ablehnung.Length > 0;

    /// <summary>Holt einen Wert, der angibt, ob die Zeile gewählt ist (ihre Verstöße stehen rechts daneben).</summary>
    public bool IstGewaehlt
    {
        get => istGewaehlt;
        internal set => SetProperty(ref istGewaehlt, value);
    }

    /// <summary>Holt die Verstöße, z. B. <c>3 von 15</c> oder <c>–</c>, wenn nur Kosten bekannt sind.</summary>
    public string Verstoesse
    {
        get => verstoesse;
        internal set => SetProperty(ref verstoesse, value);
    }

    /// <summary>Holt die Kosten.</summary>
    public string Kosten
    {
        get => kosten;
        internal set => SetProperty(ref kosten, value);
    }

    /// <summary>
    /// Holt die untere Schranke des Kriteriums allein im Automodus (so viele Verstöße hat jeder Plan mindestens, wenn nur dieses
    /// Kriterium zählt und die Stufen darüber bestmöglich sind), z. B. <c>≥ 2</c>, oder leer, wenn es keine gibt.
    /// </summary>
    public string Bestmoeglich
    {
        get => bestmoeglich;
        internal set => SetProperty(ref bestmoeglich, value);
    }

    /// <summary>
    /// Holt einen Wert, der angibt, ob sich eine Grenze einstellen lässt (Automodus, Kriterium mit Anzahl; nicht bei den harten
    /// Fehlern).
    /// </summary>
    public bool HatGrenze => Kriterium is Kostenkriterium k && bearbeitung?.GrenzeSetzen is not null && Stufeneinteilung.HatAnzahl(k);

    /// <summary>
    /// Holt oder setzt die Grenze des Staffelleiters: höchstens so viele Verstöße, wenn möglich (leer = keine). Eine Eingabe gilt
    /// sofort, auch für die laufende Generierung; was keine Zahl ≥ 0 ist, hebt die Grenze auf.
    /// </summary>
    public string Grenze
    {
        get => grenze;
        set
        {
            string neu = (value ?? string.Empty).Trim();
            int? wert = int.TryParse(neu, NumberStyles.Integer, CultureInfo.InvariantCulture, out int w) && w >= 0 ? w : null;
            string eingabe = neu;
            neu = wert?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            if (neu == grenze)
            {
                // Nur wenn die Eingabe anders aussah (z. B. Buchstaben): das Feld zurücksetzen. Sonst nicht – jedes unnötige
                // Neusetzen des Texts stellte den Cursor um.
                if (eingabe != neu)
                {
                    OnPropertyChanged();
                }

                return;
            }

            grenze = neu;
            OnPropertyChanged();
            if (Kriterium is Kostenkriterium k)
            {
                bearbeitung?.GrenzeSetzen?.Invoke(k, wert);
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob der Plan über der Grenze liegt (rot).</summary>
    public bool UeberGrenze
    {
        get => ueberGrenze;
        internal set => SetProperty(ref ueberGrenze, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob die Schranke gerade berechnet wird (Sanduhr).</summary>
    public bool BestmoeglichRechnet
    {
        get => bestmoeglichRechnet;
        internal set => SetProperty(ref bestmoeglichRechnet, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob der Plan die Schranke erreicht (besser geht es nicht).</summary>
    public bool BestmoeglichErreicht
    {
        get => bestmoeglichErreicht;
        internal set => SetProperty(ref bestmoeglichErreicht, value);
    }

    /// <summary>Holt die Kopfzeile der Stufe, wenn die Zeile die erste ihrer Stufe ist (Automodus); sonst <c>null</c>.</summary>
    public Stufenkopf? Kopf
    {
        get => kopf;
        internal set
        {
            if (SetProperty(ref kopf, value))
            {
                OnPropertyChanged(nameof(HatKopf));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob über der Zeile die Kopfzeile ihrer Stufe steht.</summary>
    public bool HatKopf => Kopf is not null;

    /// <summary>Holt den Zustand für die Farbe.</summary>
    public Qualitaetszustand Zustand
    {
        get => zustand;
        internal set => SetProperty(ref zustand, value);
    }

    /// <summary>Holt den Befehl „in Stufe A“.</summary>
    public IRelayCommand EinstufenACommand { get; }

    /// <summary>Holt den Befehl „in Stufe B“.</summary>
    public IRelayCommand EinstufenBCommand { get; }

    /// <summary>Holt den Befehl „in Stufe C“.</summary>
    public IRelayCommand EinstufenCCommand { get; }

    /// <summary>Holt den Befehl „in Stufe D“.</summary>
    public IRelayCommand EinstufenDCommand { get; }

    /// <summary>Holt den Befehl „zählt nicht“.</summary>
    public IRelayCommand WeglassenCommand { get; }

    /// <summary>Holt den Befehl „nach oben“ (wichtiger innerhalb der Stufe).</summary>
    public IRelayCommand HochCommand { get; }

    /// <summary>Holt den Befehl „nach unten“ (weniger wichtig innerhalb der Stufe).</summary>
    public IRelayCommand RunterCommand { get; }

    private bool HatAnzahl => Kriterium is Kostenkriterium k && Stufeneinteilung.HatAnzahl(k);

    /// <summary>Zeigt die eingestellten Punkte (ohne sie neu zu setzen).</summary>
    /// <param name="wert">Die Punkte, oder <c>null</c>.</param>
    /// <param name="weitere">Was jeder weitere Verstoß derselben Mannschaft zusätzlich zählt.</param>
    internal void PunkteAnzeigen(int? wert, int weitere)
    {
        PunkteHinweis = weitere > 0 ? string.Create(CultureInfo.InvariantCulture, $"+{weitere}") : string.Empty;
        string text = wert?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        if (text != punkte)
        {
            punkte = text;
            OnPropertyChanged(nameof(Punkte));
            OnPropertyChanged(nameof(ZeigtPunkte));
        }
    }

    /// <summary>Zeigt die gespeicherte Grenze und ob der Plan darüber liegt (ohne sie neu zu setzen).</summary>
    /// <param name="wert">Die Grenze, oder <c>null</c>.</param>
    /// <param name="anzahl">Die Verstöße des Plans, oder <c>null</c>.</param>
    internal void GrenzeAnzeigen(int? wert, int? anzahl)
    {
        string text = wert?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        if (text != grenze)
        {
            grenze = text;
            OnPropertyChanged(nameof(Grenze));
        }

        UeberGrenze = wert is int g && anzahl is int a && a > g;
    }

    private void Einstufen(Klassenstufe neu)
    {
        if (Kriterium is Kostenkriterium k)
        {
            bearbeitung?.Einstufen(k, neu);
        }
    }
}
