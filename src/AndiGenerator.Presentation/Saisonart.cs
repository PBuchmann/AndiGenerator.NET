// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;

namespace AndiGenerator.Presentation;

/// <summary>Eine Art von Verstoß in der Saisonmatrix (Schalter unter den Tachos).</summary>
/// <param name="Kriterium">Das Kriterium.</param>
/// <param name="Stufe">Sein Gewicht.</param>
/// <param name="Name">Kurzer Name, z. B. „Heim/Auswärts“.</param>
/// <param name="Anzahl">Verstöße im Plan (wie die Bewertung sie zählt).</param>
/// <param name="Zeichen">Wie die Verstöße erscheinen.</param>
/// <param name="Sichtbar">Ob die Matrix sie zeigt.</param>
public sealed record Saisonart(Kostenkriterium Kriterium, Stufe Stufe, string Name, int Anzahl, Saisonzeichen Zeichen, bool Sichtbar)
{
    /// <summary>Holt die Anzahl als Text.</summary>
    public string AnzahlText => Anzahl.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Holt einen Wert, der angibt, ob die Verstöße an keinem Termin hängen (z. B. gemeinsame Auswärtsfahrten): Die Matrix zeigt sie nicht, die Karte schon.</summary>
    public bool OhneTermin { get; init; }

    /// <summary>Holt den Hinweis zum Schalter.</summary>
    public string Hinweis => OhneTermin
        ? "Hängt an keinem einzelnen Termin – steht nicht in der Matrix. Klick: was es bedeutet, „Verringern“ und ob es noch besser ginge."
        : "Klick: nur diese Art in der Matrix, dazu „Verringern“ und ob sie noch besser ginge. Noch ein Klick zeigt wieder alle.";

    /// <summary>Holt den Vorschlag, die Art eine Stufe wichtiger zu machen, oder <c>null</c>.</summary>
    public Verschiebevorschlag? Vorschlag { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob die Art nach links (wichtiger) kann.</summary>
    public bool KannLinks => Stufe != Engine.Inseln.Stufe.A;

    /// <summary>Holt einen Wert, der angibt, ob die Art nach rechts (weniger wichtig) kann.</summary>
    public bool KannRechts => Stufe != Engine.Inseln.Stufe.C;

    /// <summary>Holt einen Wert, der angibt, ob Verschieben nach links ohne Nachteil geht (grüner Pfeil).</summary>
    public bool LinksGut => Vorschlag is { OhneNachteil: true };

    /// <summary>Holt einen Wert, der angibt, ob Verschieben nach links geht, aber etwas kostet (oranger Pfeil).</summary>
    public bool LinksMitPreis => Vorschlag is { OhneNachteil: false };

    /// <summary>Holt den Hinweis am Pfeil nach links.</summary>
    public string LinksHinweis => Vorschlag?.Text ?? (Stufe == Engine.Inseln.Stufe.B ? "Zur Pflicht machen" : "Zum Wunsch der Vereine machen");

    /// <summary>Holt den Hinweis am Pfeil nach rechts.</summary>
    public string RechtsHinweis => Stufe == Engine.Inseln.Stufe.A ? "Nur noch Wunsch der Vereine" : "Nur noch Feinschliff";

    /// <summary>Holt einen Wert, der angibt, ob die Art keine Verstöße hat (klein, mit Haken).</summary>
    public bool Erfuellt => Anzahl == 0;

    /// <summary>Holt die Grenze des Klassenleiters (höchstens so viele Verstöße), oder <c>null</c>.</summary>
    public int? Grenze { get; init; }

    /// <summary>Holt einen Wert, der angibt, ob die Anzahl über der Grenze liegt.</summary>
    public bool UeberGrenze => Grenze is int g && Anzahl > g;

    /// <summary>Holt die Anzahl oder einen Haken, mit Grenze z. B. „3 · max 0“.</summary>
    public string Zahl => (Anzahl == 0 ? "✓" : AnzahlText) + (Grenze is int g ? " · max " + g.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty);

    /// <summary>Holt einen Wert, der angibt, ob die Art gewählt ist (die Matrix zeigt nur sie).</summary>
    public bool Gewaehlt { get; init; }
}
