// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AndiGenerator.Presentation;

/// <summary>Eine Stufe auf der Seite „Planung“ des normalen Modus: Pflicht, Wünsche der Vereine oder Feinschliff.</summary>
public sealed class Normalstufe : ObservableObject
{
    private string zusammenfassung = string.Empty;
    private bool bestmoeglich;
    private IReadOnlyList<Normalkriterium> zeilen = [];

    /// <summary>Initialisiert die Stufe.</summary>
    /// <param name="stufe">Die Stufe.</param>
    /// <param name="titel">Die Überschrift, z. B. „Pflicht“.</param>
    /// <param name="erklaerung">Was zu der Stufe gehört, in einem Satz.</param>
    /// <param name="leer">Der Text, wenn es nichts zu zeigen gibt.</param>
    internal Normalstufe(Stufe stufe, string titel, string erklaerung, string leer)
    {
        Stufe = stufe;
        Titel = titel;
        Erklaerung = erklaerung;
        Leer = leer;
    }

    /// <summary>Holt die Stufe.</summary>
    public Stufe Stufe { get; }

    /// <summary>Holt die Marke, z. B. „MUSS“.</summary>
    public string Marke => Stufe switch
    {
        Stufe.A => "MUSS",
        Stufe.B => "SOLL",
        _ => "FEIN",
    };

    /// <summary>Holt die Überschrift.</summary>
    public string Titel { get; }

    /// <summary>Holt, was zu der Stufe gehört.</summary>
    public string Erklaerung { get; }

    /// <summary>Holt den Text, wenn es keine Zeilen gibt.</summary>
    public string Leer { get; }

    /// <summary>Holt die Zusammenfassung, z. B. „3 Verstöße – besser geht es nicht (bewiesen)“.</summary>
    public string Zusammenfassung
    {
        get => zusammenfassung;
        internal set => SetProperty(ref zusammenfassung, value);
    }

    /// <summary>Holt einen Wert, der angibt, ob die Stufe bestmöglich ist (bewiesen).</summary>
    public bool Bestmoeglich
    {
        get => bestmoeglich;
        internal set => SetProperty(ref bestmoeglich, value);
    }

    /// <summary>Holt die Kriterien.</summary>
    public IReadOnlyList<Normalkriterium> Zeilen
    {
        get => zeilen;
        internal set
        {
            if (SetProperty(ref zeilen, value))
            {
                OnPropertyChanged(nameof(HatZeilen));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es Zeilen gibt.</summary>
    public bool HatZeilen => Zeilen.Count > 0;
}
