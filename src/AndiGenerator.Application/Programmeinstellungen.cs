// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

namespace AndiGenerator.Application;

/// <summary>
/// Einstellungen des Programms, unabhängig von einer Staffel (neu, im Original nicht vorhanden). Gespeichert als kleine
/// Textdatei im eigenen Ordner, eine Zeile <c>Schlüssel=Wert</c> je Einstellung; Unbekanntes wird übergangen.
/// </summary>
/// <param name="UpdatesSuchen">Beim Start auf GitHub nach einer neuen Version suchen.</param>
/// <param name="Expertenmodus">
/// Das Programm startet im Expertenmodus (Peter, 29.10.2026: einmal gewählt, bleibt es dabei); sonst im normalen Modus.
/// </param>
/// <param name="VersuchSzenarien">
/// Versuch (Peter, 07.11.2026): Die untere Schranke merkt sich ihre Rechnungen, solange die Staffel offen ist, und rechnet neben
/// Stufe A die Szenarien „A + Kriterium“; <c>false</c> = wie bisher (Zeile <c>versuch-szenarien=nein</c>).
/// </param>
/// <param name="VerbandKennung">
/// Der Verband der Staffeln (Peter, 19.12.2026: einmal gewählt und gespeichert, in den Einstellungen änderbar), als
/// <see cref="Verband.Kennung"/>; aus ihm ergibt sich später die Einstufung der Kriterien. <c>null</c>, solange keiner gewählt
/// ist: Dann fragt das Programm beim Start einmal danach und es gilt der <see cref="Verband.Standard"/>.
/// </param>
public sealed record Programmeinstellungen(bool UpdatesSuchen, bool Expertenmodus = false, bool VersuchSzenarien = true, string? VerbandKennung = null)
{
    /// <summary>Name der Datei im eigenen Ordner.</summary>
    public const string Dateiname = "programm-einstellungen.txt";

    private const string SchluesselUpdates = "updates-suchen";

    private const string SchluesselModus = "modus";

    private const string SchluesselSzenarien = "versuch-szenarien";

    private const string SchluesselVerband = "verband";

    /// <summary>Holt die Standardeinstellungen (Update-Suche an).</summary>
    public static Programmeinstellungen Standard { get; } = new(UpdatesSuchen: true);

    /// <summary>Holt den gewählten Verband (ohne Wahl den <see cref="Verband.Standard"/>).</summary>
    public Verband GewaehlterVerband => Verband.Finden(VerbandKennung);

    /// <summary>Holt einen Wert, der angibt, ob der Verband schon gewählt wurde.</summary>
    public bool VerbandFestgelegt => VerbandKennung is not null;

    /// <summary>Liest die Einstellungen; fehlt die Datei oder ein Wert, gilt der Standard.</summary>
    /// <param name="basis">Der eigene Ordner.</param>
    /// <returns>Die Einstellungen.</returns>
    /// <exception cref="IOException">Die Datei konnte nicht gelesen werden.</exception>
    public static Programmeinstellungen Laden(string basis)
    {
        ArgumentException.ThrowIfNullOrEmpty(basis);
        string pfad = Path.Combine(basis, Dateiname);
        if (!File.Exists(pfad))
        {
            return Standard;
        }

        Programmeinstellungen ergebnis = Standard;
        foreach (string zeile in File.ReadAllLines(pfad))
        {
            string[] teile = zeile.Split('=', 2, StringSplitOptions.TrimEntries);
            if (teile.Length == 2 && teile[0] == SchluesselUpdates && teile[1] is "ja" or "nein")
            {
                ergebnis = ergebnis with { UpdatesSuchen = teile[1] == "ja" };
            }

            if (teile.Length == 2 && teile[0] == SchluesselModus && teile[1] is "experte" or "normal")
            {
                ergebnis = ergebnis with { Expertenmodus = teile[1] == "experte" };
            }

            if (teile.Length == 2 && teile[0] == SchluesselSzenarien && teile[1] is "ja" or "nein")
            {
                ergebnis = ergebnis with { VersuchSzenarien = teile[1] == "ja" };
            }

            if (teile.Length == 2 && teile[0] == SchluesselVerband && Verband.Alle.Any(v => v.Kennung == teile[1]))
            {
                ergebnis = ergebnis with { VerbandKennung = teile[1] };
            }
        }

        return ergebnis;
    }

    /// <summary>Speichert die Einstellungen.</summary>
    /// <param name="basis">Der eigene Ordner.</param>
    /// <exception cref="IOException">Die Datei konnte nicht geschrieben werden.</exception>
    public void Speichern(string basis)
    {
        ArgumentException.ThrowIfNullOrEmpty(basis);
        Directory.CreateDirectory(basis);
        List<string> zeilen = [SchluesselUpdates + "=" + (UpdatesSuchen ? "ja" : "nein"), SchluesselModus + "=" + (Expertenmodus ? "experte" : "normal"), SchluesselSzenarien + "=" + (VersuchSzenarien ? "ja" : "nein")];
        if (VerbandKennung is not null)
        {
            zeilen.Add(SchluesselVerband + "=" + VerbandKennung);
        }

        File.WriteAllLines(Path.Combine(basis, Dateiname), zeilen);
    }
}
