// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Persistence.Plandaten;

namespace AndiGenerator.Application;

/// <summary>Seite „Pflichtspieltage“ (Original <c>TDialogPanelMandatoryDays</c>).</summary>
public sealed partial class Datenbearbeitung
{
    /// <summary>
    /// Attribut am Knoten <c>plan</c>: der Verband und die Zeiträume, die das Programm aus seinem Profil eingetragen hat, z. B.
    /// <c>dttb;01.09.2026-31.10.2026;…</c>. So lassen sie sich beim Wechsel des Profils von denen des Staffelleiters unterscheiden.
    /// </summary>
    private const string MindestspieleAttribut = "mindestspiele";

    /// <summary>Liest die Pflichtspielzeiträume (Original <c>DateListFromData</c>), sortiert nach Von, Bis und Anzahl.</summary>
    /// <returns>Die Zeiträume.</returns>
    public IReadOnlyList<Pflichtspielzeit> Pflichtspielzeiten() => PflichtspielzeitenAus(Arbeitsstand);

    /// <summary>Liest die Pflichtspielzeiträume des click-TT-Stands.</summary>
    /// <returns>Die Zeiträume oder <c>null</c> ohne Standard.</returns>
    public IReadOnlyList<Pflichtspielzeit>? PflichtspielzeitenStandard() => Standard is null ? null : PflichtspielzeitenAus(Standard);

    /// <summary>Schreibt die Pflichtspielzeiträume in der angegebenen Reihenfolge (Original <c>FormToData</c>).</summary>
    /// <param name="zeiten">Die Zeiträume.</param>
    public void PflichtspielzeitenSpeichern(IEnumerable<Pflichtspielzeit> zeiten)
    {
        ArgumentNullException.ThrowIfNull(zeiten);
        List<Pflichtspielzeit> liste = zeiten.ToList();
        Arbeitsstand.KinderEntfernen("mandatorygames");
        foreach (Pflichtspielzeit z in liste)
        {
            var knoten = new DatenKnoten("mandatorygames", Arbeitsstand);
            knoten.Setzen("datefrom", z.Von.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture));
            knoten.Setzen("dateto", z.Bis.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture));
            knoten.Setzen("numbergames", z.Anzahl);
        }
    }

    /// <summary>
    /// Trägt die Mindestspiele eines Verbandsprofils als Pflichtspielzeiten ein und entfernt die des vorigen Profils (Peter,
    /// 26.12.2026). Zeiträume aus click-TT und selbst eingetragene bleiben. Ist das Profil schon eingetragen, ändert sich nichts –
    /// auch nicht, was der Staffelleiter danach an den Zeiträumen geändert hat.
    /// </summary>
    /// <param name="verband">Der Verband, dessen Mindestspiele gelten.</param>
    /// <param name="beginn">Erster Tag der Saison.</param>
    /// <param name="ende">Letzter Tag der Saison.</param>
    /// <returns><c>true</c>, wenn sich etwas geändert hat.</returns>
    public bool MindestspieleAnwenden(Verband verband, DateOnly beginn, DateOnly ende)
    {
        ArgumentNullException.ThrowIfNull(verband);
        string[] vermerk = Arbeitsstand.Lesen(MindestspieleAttribut).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (vermerk.Length > 0 && vermerk[0] == verband.Kennung)
        {
            return false;
        }

        IReadOnlyList<Pflichtspielzeit> vorher = Pflichtspielzeiten();
        IReadOnlyList<Pflichtspielzeit> clickTt = PflichtspielzeitenStandard() ?? [];
        IReadOnlyList<Pflichtspielzeit> ohneAlte = Verbandsprofil.OhneAndereVerbaende(vorher, verband, beginn, ende);
        List<Pflichtspielzeit> neu = [.. vorher.Where(z => clickTt.Contains(z) || (ohneAlte.Contains(z) && !vermerk.Contains(Zeitraum(z))))];
        List<Pflichtspielzeit> profil = [.. Verbandsprofil.Mindestspielzeiten(verband, beginn, ende).Where(z => !clickTt.Any(c => Zeitraum(c) == Zeitraum(z)))];
        HashSet<string> zeitraeume = [.. profil.Select(Zeitraum)];
        neu = [.. neu.Where(z => !zeitraeume.Contains(Zeitraum(z))), .. profil];

        // Ohne Mindestspiele im Profil und ohne Reste bleibt die Staffel unberührt (keine Änderungsdatei nur wegen des Vermerks).
        bool gleich = neu.Count == vorher.Count && neu.All(vorher.Contains);
        if (gleich && profil.Count == 0 && vermerk.Length == 0)
        {
            return false;
        }

        PflichtspielzeitenSpeichern(neu.OrderBy(z => z.Von).ThenBy(z => z.Bis));
        Arbeitsstand.Setzen(MindestspieleAttribut, profil.Count == 0 ? string.Empty : string.Join(';', profil.Select(Zeitraum).Prepend(verband.Kennung)));
        return true;
    }

    private static string Zeitraum(Pflichtspielzeit z) => string.Create(CultureInfo.InvariantCulture, $"{z.Von:dd.MM.yyyy}-{z.Bis:dd.MM.yyyy}");

    private static List<Pflichtspielzeit> PflichtspielzeitenAus(DatenKnoten plan) =>
        plan.KinderMitNamen("mandatorygames")
            .Select(k => new Pflichtspielzeit(Datum(k.Lesen("datefrom")), Datum(k.Lesen("dateto")), k.LesenZahl("numbergames")))
            .OrderBy(z => z.Von)
            .ThenBy(z => z.Bis)
            .ThenBy(z => z.Anzahl)
            .ToList();
}
