// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>
/// Ein Tischtennisverband (neu, im Original nicht vorhanden; Peter, 19.12.2026): Die Verbände unterscheiden sich in den Regeln und
/// damit später in der Einstufung der Kriterien in A, B und C (Verbandsprofil). Der Verband wird einmal gewählt und in den
/// <see cref="Programmeinstellungen"/> gespeichert; in den Einstellungen lässt er sich ändern.
/// </summary>
/// <param name="Kennung">Kurzname in der Einstellungsdatei, klein geschrieben.</param>
/// <param name="Name">Name zur Anzeige.</param>
public sealed record Verband(string Kennung, string Name)
{
    /// <summary>Die Kennung des Verbands, der gilt, solange keiner gewählt ist.</summary>
    public const string StandardKennung = "rttvr";

    /// <summary>Holt den Tischtennisverband Rheinland/Rheinhessen (RTTVR).</summary>
    public static Verband Rttvr { get; } = new(StandardKennung, "RTTVR (Rheinland/Rheinhessen)");

    /// <summary>
    /// Holt die Verbände, die das Programm kennt: der RTTVR und die Konfigurationen des Meinl-Generators (BTTV, BaTTV, DTTB, HTTV,
    /// TTVWH). Bisher gibt es nur für den RTTVR ein Verbandsprofil; die übrigen lassen sich wählen und verwenden vorerst dieselben
    /// Regeln.
    /// </summary>
    public static IReadOnlyList<Verband> Alle { get; } =
    [
        Rttvr,
        new("bttv", "BTTV (Bayern)"),
        new("battv", "BaTTV (Baden)"),
        new("dttb", "DTTB (Deutscher Tischtennis-Bund)"),
        new("httv", "HTTV (Hessen)"),
        new("ttvwh", "TTVWH (Württemberg-Hohenzollern)"),
    ];

    /// <summary>Holt den Verband, der gilt, solange keiner gewählt ist.</summary>
    public static Verband Standard => Rttvr;

    /// <summary>Sucht einen Verband nach seiner Kennung.</summary>
    /// <param name="kennung">Die Kennung aus der Einstellungsdatei oder <c>null</c>.</param>
    /// <returns>Der Verband; bei einer unbekannten Kennung der <see cref="Standard"/>.</returns>
    public static Verband Finden(string? kennung) => Alle.FirstOrDefault(v => v.Kennung == kennung) ?? Standard;

    /// <inheritdoc />
    public override string ToString() => Name;
}
