// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Persistence.Tests;

/// <summary>
/// Test mit HiGHS auf einer Eingabe, die es nur in den privaten Referenzdaten gibt (echte Namen, nicht im Repository):
/// übersprungen, wenn die Datei im Referenzordner (<c>eingabe</c>) fehlt – mit der Umgebungsvariablen ANDIGEN_REFERENZ läuft er
/// gegen die privaten Daten –, und wie <see cref="HighsFactAttribute"/> unter Windows auf ARM64.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class HighsFactMitReferenzAttribute : FactAttribute
{
    /// <summary>Initialisiert das Attribut.</summary>
    /// <param name="datei">Der Name der Eingabe im Ordner <c>eingabe</c> der Referenzdaten.</param>
    public HighsFactMitReferenzAttribute(string datei) => Skip = HighsPlattform.Grund ?? Fehlt(datei);

    private static string? Fehlt(string datei)
    {
        try
        {
            return File.Exists(Path.Combine(Testdaten.Referenz, "eingabe", datei))
                ? null
                : $"{datei} gibt es nur in den privaten Referenzdaten (ANDIGEN_REFERENZ setzen).";
        }
        catch (DirectoryNotFoundException)
        {
            return "Referenzordner nicht gefunden (ANDIGEN_REFERENZ setzen).";
        }
    }
}
