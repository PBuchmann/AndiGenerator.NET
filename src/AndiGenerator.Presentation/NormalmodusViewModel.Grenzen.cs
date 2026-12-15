// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Application;
using AndiGenerator.Engine.Inseln;
using CommunityToolkit.Mvvm.Input;

namespace AndiGenerator.Presentation;

/// <summary>
/// Höchstwerte je Kriterium im normalen Modus (Peter, 30.11.2026: z. B. Pflichtspieltage und Sperrtermine auf 0): In der Leiste
/// des gewählten Kriteriums steht „Höchstens“; jeder Verstoß darüber zählt wie ein harter Fehler, wenn möglich – wie die Grenzen
/// der Qualitätsansicht im Expertenmodus. Beim Rechnen gilt eine neue Grenze sofort (ohne Neustart), in der Bewertung beim
/// nächsten Rechnen (Verringern oder Von vorn planen). Gespeichert wird sie nicht: Sie gilt bis zur nächsten Staffel.
/// </summary>
public sealed partial class NormalmodusViewModel
{
    private IReadOnlyDictionary<Kostenkriterium, int> eigeneGrenzen = new Dictionary<Kostenkriterium, int>();
    private string grenzeEingabe = string.Empty;
    private string grenzeMeldung = string.Empty;
    private IRelayCommand? grenzeCommand;

    /// <summary>Holt die Grenzen des Klassenleiters je Kriterium in dieser Sitzung (leer: keine).</summary>
    public IReadOnlyDictionary<Kostenkriterium, int> Grenzen => eigeneGrenzen;

    /// <summary>Holt oder setzt die Eingabe „Höchstens“ für das gewählte Kriterium (leer: keine Grenze).</summary>
    public string GrenzeEingabe
    {
        get => grenzeEingabe;
        set => SetProperty(ref grenzeEingabe, value ?? string.Empty);
    }

    /// <summary>Holt die Meldung nach dem Setzen einer Grenze, z. B. „Sperrtermine: höchstens 0 – gilt ab sofort.“.</summary>
    public string GrenzeMeldung
    {
        get => grenzeMeldung;
        private set
        {
            if (SetProperty(ref grenzeMeldung, value))
            {
                OnPropertyChanged(nameof(HatGrenzeMeldung));
            }
        }
    }

    /// <summary>Holt einen Wert, der angibt, ob es eine Meldung zur Grenze gibt.</summary>
    public bool HatGrenzeMeldung => GrenzeMeldung.Length > 0;

    /// <summary>Holt den Befehl „Festlegen“: setzt die Grenze des gewählten Kriteriums (leer oder ungültig: hebt sie auf).</summary>
    public IRelayCommand GrenzeCommand => grenzeCommand ??= new RelayCommand(() =>
    {
        if (gewaehlteArt is Kostenkriterium k)
        {
            // Eine Grenze von Hand beendet den Grenzversuch des Programms (Peter, 15.12.2026).
            grenzversuchFertig = true;
            GrenzeSetzen(k, int.TryParse(GrenzeEingabe.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int wert) ? wert : null);
        }
    });

    /// <summary>Setzt oder löscht die Grenze eines Kriteriums: für die laufende Suche sofort, sonst beim nächsten Rechnen.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="wert">Die Grenze, oder <c>null</c> zum Löschen.</param>
    internal void GrenzeSetzen(Kostenkriterium k, int? wert)
    {
        if (!Stufeneinteilung.HatAnzahl(k))
        {
            return;
        }

        IReadOnlyDictionary<Kostenkriterium, int> neu = Kriteriengrenzen.Mit(eigeneGrenzen, k, wert);
        string name = Planqualitaet.Name(k);
        bool rechnet = Seite == Normalseite.Planung && suche is not null;
        string wann = rechnet ? "gilt ab sofort" : "gilt beim nächsten Rechnen (Verringern oder Von vorn planen)";
        GrenzeMeldung = wert is int w
            ? string.Create(Deutsch, $"„{name}“: höchstens {w} – {wann}. Jeder Verstoß darüber zählt wie ein Spiel ohne gültigen Termin, wenn es sich vermeiden lässt.")
            : $"„{name}“: keine Grenze mehr – {wann}.";
        GrenzeEingabe = wert?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        if (Kriteriengrenzen.Text(neu) == Kriteriengrenzen.Text(eigeneGrenzen))
        {
            return;
        }

        eigeneGrenzen = neu;
        OnPropertyChanged(nameof(Grenzen));
        if (rechnet && suche is { } laufend)
        {
            einteilungsauftrag = einteilungsauftrag.ContinueWith(_ => laufend.GrenzenAendern(neu), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }

        SaisonNeu(null);
    }

    /// <summary>Die Grenze eines Kriteriums als kurzer Text für die Leiste, z. B. „ · höchstens 0“.</summary>
    private string GrenzeZusatz(Kostenkriterium k) =>
        eigeneGrenzen.TryGetValue(k, out int g) ? string.Create(Deutsch, $" · höchstens {g}") : string.Empty;

    /// <summary>Vergisst die Grenzen (andere Staffel).</summary>
    private void GrenzenVergessen()
    {
        eigeneGrenzen = new Dictionary<Kostenkriterium, int>();
        GrenzeEingabe = string.Empty;
        GrenzeMeldung = string.Empty;
        OnPropertyChanged(nameof(Grenzen));
    }
}
