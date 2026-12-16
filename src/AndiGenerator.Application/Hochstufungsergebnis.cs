// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace AndiGenerator.Application;

/// <summary>Der Vergleich „Kann-Kriterien in die Pflicht“ (<see cref="Hochstufung"/>).</summary>
/// <param name="Lohnt">Ob es ohne großen Nachteil geht (dann stuft das Programm hoch).</param>
/// <param name="Vorher">Die Verstöße der Kriterien jetzt (zusammen).</param>
/// <param name="Nachher">Ihre Verstöße im Plan von HiGHS.</param>
/// <param name="PflichtVorher">Die Pflichtverstöße jetzt (mit harten Fehlern).</param>
/// <param name="PflichtNachher">Die Pflichtverstöße im Plan von HiGHS.</param>
/// <param name="WuenscheVorher">Die Wunschverstöße jetzt.</param>
/// <param name="WuenscheNachher">Die Wunschverstöße im Plan von HiGHS.</param>
public sealed record Hochstufungsergebnis(bool Lohnt, int Vorher, int Nachher, int PflichtVorher, int PflichtNachher, int WuenscheVorher, int WuenscheNachher)
{
    /// <summary>Der Preis in Worten, z. B. „30 → 0, Pflicht 1 → 2, Wünsche 46 → 70“.</summary>
    /// <returns>Der Text.</returns>
    public string Preis()
    {
        CultureInfo de = CultureInfo.GetCultureInfo("de-DE");
        string pflicht = PflichtNachher == PflichtVorher ? "Pflicht gleich" : string.Create(de, $"Pflicht {PflichtVorher} → {PflichtNachher}");
        string wuensche = WuenscheNachher == WuenscheVorher ? "Wünsche gleich" : string.Create(de, $"Wünsche {WuenscheVorher} → {WuenscheNachher}");
        return string.Create(de, $"{Vorher} → {Nachher}, {pflicht}, {wuensche}");
    }
}
