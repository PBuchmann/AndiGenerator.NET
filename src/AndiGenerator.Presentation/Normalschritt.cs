// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace AndiGenerator.Presentation;

/// <summary>
/// Ein Schritt im Fahrplan des normalen Modus (Peter, 23.11.2026: der aktuelle Schritt und die kommenden plakativ): erledigt
/// mit Ergebnis, der laufende mit seinen Zahlen, die kommenden nummeriert.
/// </summary>
/// <param name="Nummer">Die Nummer (ab 1).</param>
/// <param name="Titel">Der Name, z. B. „Wechsel Heim/Auswärts“.</param>
/// <param name="Art">Wie weit der Schritt ist.</param>
/// <param name="Ergebnis">Das Ergebnis in wenigen Worten (erledigt) oder ein Hinweis (kommt), sonst leer.</param>
public sealed record Normalschritt(int Nummer, string Titel, Schrittart Art, string Ergebnis)
{
    /// <summary>Holt einen Wert, der angibt, ob das Ergebnis von HiGHS bewiesen ist (Siegel „BEWIESEN“).</summary>
    public bool Bewiesen { get; init; }

    /// <summary>Holt die Verstöße zu Beginn des laufenden Schritts, oder leer.</summary>
    public string Von { get; init; } = string.Empty;

    /// <summary>Holt die Verstöße jetzt (laufender Schritt), oder leer.</summary>
    public string Jetzt { get; init; } = string.Empty;

    /// <summary>Holt die Verbesserung, z. B. „−12“, oder leer.</summary>
    public string Gewinn { get; init; } = string.Empty;

    /// <summary>Holt, wie lange der laufende Schritt schon läuft, z. B. „1:20 min“.</summary>
    public string Seit { get; init; } = string.Empty;

    /// <summary>Holt einen Satz, was der laufende Schritt tut.</summary>
    public string Erklaerung { get; init; } = string.Empty;

    /// <summary>Holt die Zahl aller Schritte (für „Schritt 4 von 5“).</summary>
    public int Anzahl { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob es der letzte Schritt ist (ohne Linie darunter).</summary>
    public bool Letzter { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob der Schritt erledigt ist.</summary>
    public bool IstErledigt => Art == Schrittart.Erledigt;

    /// <summary>Holt einen Wert, der angibt, ob der Schritt gerade läuft.</summary>
    public bool IstAktuell => Art == Schrittart.Aktuell;

    /// <summary>Holt einen Wert, der angibt, ob der Schritt nicht gerade läuft (kompakte Zeile).</summary>
    public bool IstZeile => Art != Schrittart.Aktuell;

    /// <summary>Holt einen Wert, der angibt, ob der Schritt als Nächstes kommt.</summary>
    public bool IstNaechster => Art == Schrittart.Naechster;

    /// <summary>Holt einen Wert, der angibt, ob der Schritt später kommt.</summary>
    public bool KommtSpaeter => Art == Schrittart.Kommt;

    /// <summary>Holt einen Wert, der angibt, ob statt des Hakens die Nummer im Kreis steht.</summary>
    public bool ZeigtNummer => Art != Schrittart.Erledigt;

    /// <summary>Holt einen Wert, der angibt, ob der laufende Schritt Zahlen hat (von → jetzt).</summary>
    public bool HatZahlen => Jetzt.Length > 0;

    /// <summary>Holt die Nummer als Text.</summary>
    public string NummerText => Nummer.ToString(CultureInfo.InvariantCulture);

    /// <summary>Holt die Kopfzeile der Karte, z. B. „Schritt 4 von 5 · seit 1:20 min“.</summary>
    public string Kopf => string.Create(CultureInfo.GetCultureInfo("de-DE"), $"Schritt {Nummer} von {Anzahl}{(Seit.Length > 0 ? " · seit " + Seit : string.Empty)}");
}
