// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Engine.Schranke;

/// <summary>
/// Was der Rechner hergibt, auf dem das Programm läuft (Peter, 15.12.2026: die Einstellung soll vom Rechner abhängen, Kerne und
/// Arbeitsspeicher so weit wie möglich nutzen). Jede gleichzeitige HiGHS-Rechnung braucht einen Kern und bei einer Liga wie R07
/// rund 300 MB (gemessen: 1 Lauf 1,0 GB, 4 Läufe 1,9 GB); mit Reserve werden 400 MB angesetzt. Neben HiGHS bleiben 1,5 GB für die
/// Suche und die Oberfläche, und genutzt werden höchstens 70 % des Arbeitsspeichers – der Rechner soll bedienbar bleiben.
/// </summary>
public static class Rechnerausstattung
{
    /// <summary>So viel Speicher wird je gleichzeitiger HiGHS-Rechnung angesetzt.</summary>
    internal const long JeHighsLauf = 400L * 1024 * 1024;

    /// <summary>So viel Speicher bleibt für Suche, Modelle und Oberfläche.</summary>
    internal const long Grundbedarf = 1536L * 1024 * 1024;

    /// <summary>Gets die Zahl der logischen Prozessoren.</summary>
    public static int Kerne => Environment.ProcessorCount;

    /// <summary>Gets den Arbeitsspeicher, den das Programm nutzen kann (physisch oder die Grenze eines Containers), in Bytes.</summary>
    public static long Arbeitsspeicher => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;

    /// <summary>
    /// Gets, wie viele HiGHS-Rechnungen gleichzeitig laufen dürfen: so viele, wie Kerne frei sind (einer bleibt für die Oberfläche)
    /// und der Arbeitsspeicher trägt – mindestens eine.
    /// </summary>
    public static int HighsGleichzeitig => Gleichzeitig(Kerne, Arbeitsspeicher);

    /// <summary>Wie viele HiGHS-Rechnungen ein Rechner mit diesen Kernen und diesem Arbeitsspeicher gleichzeitig trägt.</summary>
    /// <param name="kerne">Logische Prozessoren.</param>
    /// <param name="arbeitsspeicher">Arbeitsspeicher in Bytes (0 = unbekannt: nur nach Kernen).</param>
    /// <returns>Mindestens 1.</returns>
    public static int Gleichzeitig(int kerne, long arbeitsspeicher)
    {
        int nachKernen = Math.Max(1, kerne - 1);
        if (arbeitsspeicher <= 0)
        {
            return nachKernen;
        }

        long frei = (arbeitsspeicher / 10 * 7) - Grundbedarf;
        return Math.Clamp((int)Math.Min(int.MaxValue, frei / JeHighsLauf), 1, nachKernen);
    }

    /// <summary>Die Ausstattung in Worten, z. B. „16 Kerne, 32 GB Arbeitsspeicher – HiGHS rechnet bis zu 15-mal gleichzeitig“.</summary>
    /// <returns>Der Text.</returns>
    public static string Beschreibung() => string.Create(
        System.Globalization.CultureInfo.GetCultureInfo("de-DE"),
        $"{Kerne} Kerne, {Arbeitsspeicher / (1024.0 * 1024 * 1024):0.#} GB Arbeitsspeicher – HiGHS rechnet bis zu {HighsGleichzeitig}-mal gleichzeitig");
}
