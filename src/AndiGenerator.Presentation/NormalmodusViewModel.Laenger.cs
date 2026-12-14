// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Application;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Länger rechnen (Peter, 30.11.2026: Nach 5 Minuten brach die Suche ab, auch wenn der Plan kurz vorher noch besser wurde – auf
/// langsameren Rechnern zu früh). Solange die Empfehlung sagt, dass sich Weiterrechnen lohnt, verlängert das Programm kurz vor dem
/// Ende von allein um je eine Minute, insgesamt höchstens um <see cref="Variantenzeiten.Nachlauf"/>; so endet die Suche nie
/// gegen die eigene Empfehlung. Mit „5 Minuten länger“ verlängert der Klassenleiter selbst, so oft er will.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    /// <summary>So kurz vor dem geplanten Ende prüft das Programm, ob es von allein länger rechnet.</summary>
    private static readonly TimeSpan VorDemEnde = TimeSpan.FromSeconds(20);

    /// <summary>Um so viel verlängert das Programm von allein auf einmal (höchstens bis zum Nachlauf).</summary>
    private static readonly TimeSpan Verlaengerung = TimeSpan.FromMinutes(1);

    /// <summary>Um so viel verlängert der Knopf „5 Minuten länger“.</summary>
    private static readonly TimeSpan VonHandLaenger = TimeSpan.FromMinutes(5);

    private TimeSpan vonAlleinLaenger;
    private TimeSpan vonHandLaenger;
    private string laengerText = string.Empty;
    private IRelayCommand? laengerCommand;

    /// <summary>Holt, wie viel länger das Programm rechnet und warum, z. B. „Der Plan wird noch besser – das Programm rechnet 2 min länger.“.</summary>
    public string LaengerText
    {
        get => laengerText;
        private set
        {
            if (SetProperty(ref laengerText, value))
            {
                OnPropertyChanged(nameof(HatLaengerText));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es einen Text zum Längerrechnen gibt.</summary>
    public bool HatLaengerText => LaengerText.Length > 0;

    /// <summary>Holt den Befehl „5 Minuten länger“: Die laufende Suche rechnet länger (beliebig oft).</summary>
    public IRelayCommand LaengerCommand => laengerCommand ??= new RelayCommand(
        () =>
        {
            if (suche is not { } laufend)
            {
                return;
            }

            TimeSpan mehr = VonHandLaenger;
            vonHandLaenger += mehr;
            einteilungsauftrag = einteilungsauftrag.ContinueWith(_ => laufend.Verlaengern(mehr), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            LaengerText = LaengerBeschreiben();
        },
        () => suche is not null);

    /// <summary>
    /// Kurz vor dem geplanten Ende: Lohnt sich Weiterrechnen nach der Empfehlung noch (der Plan wurde vor kurzem besser, oder es
    /// gibt noch Spiele ohne gültigen Termin), rechnet die Suche eine Minute länger – insgesamt höchstens um den Nachlauf.
    /// </summary>
    /// <param name="laufend">Die laufende Suche.</param>
    /// <param name="st">Ihr Stand.</param>
    private void VonAlleinVerlaengern(Variantensuche laufend, Suchstand st)
    {
        if (st.Fertig || st.Pausiert || !HatBesten || EmpfehlungFertig || st.Gesamt - st.Zeit > VorDemEnde)
        {
            return;
        }

        TimeSpan rest = Zeiten.Nachlauf - vonAlleinLaenger;
        TimeSpan mehr = rest > Verlaengerung ? Verlaengerung : rest;
        if (mehr <= TimeSpan.Zero)
        {
            return;
        }

        vonAlleinLaenger += mehr;
        einteilungsauftrag = einteilungsauftrag.ContinueWith(_ => laufend.Verlaengern(mehr), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        LaengerText = LaengerBeschreiben();
    }

    /// <summary>Was das Programm an Zeit zugegeben hat, in Worten.</summary>
    private string LaengerBeschreiben()
    {
        var teile = new List<string>();
        if (vonAlleinLaenger > TimeSpan.Zero)
        {
            teile.Add($"Der Plan wurde noch besser – das Programm rechnet von allein {Dauer(vonAlleinLaenger)} länger (höchstens {Dauer(Zeiten.Nachlauf)}).");
        }

        if (vonHandLaenger > TimeSpan.Zero)
        {
            teile.Add($"Auf Ihren Wunsch {Dauer(vonHandLaenger)} länger.");
        }

        return string.Join(" ", teile);
    }

    /// <summary>Beginnt eine neue Suche ohne Verlängerung.</summary>
    private void LaengerVergessen()
    {
        vonAlleinLaenger = TimeSpan.Zero;
        vonHandLaenger = TimeSpan.Zero;
        LaengerText = string.Empty;
    }
}
