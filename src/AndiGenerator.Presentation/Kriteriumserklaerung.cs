// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using AndiGenerator.Rendering;

namespace AndiGenerator.Presentation;

/// <summary>
/// Erklärt die Kriterien in einfachen Worten (normaler Modus, Peter, 10.11.2026): was ein Verstoß ist, warum er stört und
/// welches Diagramm ihn zeigt – für einen Klassenleiter, der nur einmal im Jahr plant.
/// </summary>
public static class Kriteriumserklaerung
{
    /// <summary>Erklärung der Spiele ohne gültigen Termin (harte Fehler).</summary>
    public const string OhneTermin =
        "Ein Spiel hat keinen Termin, einen Termin, an dem die Heimmannschaft gar nicht spielen kann, oder liegt an einem spielfreien Tag. Solche Pläne sind nicht spielbar – diese Fehler beseitigt das Programm immer zuerst.";

    /// <summary>Was ein Verstoß gegen das Kriterium bedeutet.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Ein bis zwei Sätze.</returns>
    public static string Text(Kostenkriterium k) => k switch
    {
        Kostenkriterium.Hallenbelegung =>
            "In einer Halle finden gleichzeitig mehr Heimspiele statt, als dort Platz haben. Dann fehlen Tische – der Verein müsste ein Spiel verlegen.",
        Kostenkriterium.ParalleleSpiele =>
            "Eine Nachbarmannschaft desselben Vereins (die nächsthöhere oder nächstniedrigere) spielt am selben Tag. Dann können sich die Mannschaften nicht mit Ersatzspielern aushelfen.",
        Kostenkriterium.GleicheHeimtermine =>
            "Zwei Mannschaften eines Vereins wünschen ihre Heimspiele an denselben Tagen (synchrone Heimspiele), haben sie aber nicht zusammen.",
        Kostenkriterium.Sperrtermine =>
            "Ein Spiel liegt auf einem Termin, an dem eine der beiden Mannschaften gemeldet hat, dass sie nicht kann (Sperrtermin). Das Spiel muss dann meist verlegt werden.",
        Kostenkriterium.Ausweichtermine =>
            "Ein Heimspiel liegt auf einem Ausweichtermin – einem Termin, den der Verein nur im Notfall angeboten hat.",
        Kostenkriterium.SechzigKilometerRegel =>
            "Ein Spiel mit mehr als 60 km Anfahrt liegt unter der Woche. So weite Fahrten sollen am Wochenende stattfinden (60-km-Regel).",
        Kostenkriterium.DreiTageAbstand =>
            "Eine Mannschaft spielt zweimal innerhalb von drei Tagen. Das ist anstrengend und schwer zu besetzen.",
        Kostenkriterium.ZweiSpieleProWoche =>
            "Eine Mannschaft spielt zweimal in derselben Woche.",
        Kostenkriterium.Spielverteilung =>
            "Zwischen zwei Spielen einer Mannschaft liegt eine zu lange Pause. Die Spiele sollen sich gleichmäßig über die Runde verteilen.",
        Kostenkriterium.Heimkoppel =>
            "Ein Heimkoppeltermin oder Doppelspieltag, den der Verein in click-TT als „unbedingt“ gemeldet hat (zwei Heimspiele am selben Termin bzw. an zwei Tagen hintereinander), wurde nicht eingeplant.",
        Kostenkriterium.HeimkoppelWennMoeglich =>
            "Ein Heimkoppeltermin oder Doppelspieltag, den der Verein nur „wenn möglich“ gemeldet hat, wurde nicht eingeplant. Das ist ein Wunsch, kein Muss – deshalb steht er im Feinschliff.",
        Kostenkriterium.Auswaertskoppel =>
            "Ein Wunsch, gemeinsam auswärts zu fahren (Auswärtskoppel, z. B. Fahrgemeinschaft zu zwei Gegnern am selben Ort), wurde nicht erfüllt.",
        Kostenkriterium.UngleichHeimAuswaerts =>
            "Eine Mannschaft hat in Vor- und Rückrunde verschieden viele Heimspiele oder weicht von den Vorgaben zum Heimrecht ab.",
        Kostenkriterium.WechselHeimAuswaerts =>
            "Eine Mannschaft spielt mehrmals hintereinander zu Hause oder auswärts; drei in Folge zählen mehr als zwei. Ideal wechseln sich Heim und Auswärts ab – wie ein Schachbrett im Diagramm. Ganz ohne Doppel geht es bei gerader Mannschaftszahl nicht.",
        Kostenkriterium.AbstandHeimAuswaerts =>
            "Hin- und Rückspiel gegen denselben Gegner liegen zu dicht beieinander. Die Rückrunde soll die Gegner in ähnlicher Reihenfolge bringen wie die Vorrunde.",
        Kostenkriterium.Setzliste =>
            "Zwei ähnlich starke Mannschaften (nach der Setzliste) treffen schon früh in der Runde aufeinander. Die Spitzenspiele sollen eher am Ende stehen, damit die Runde spannend bleibt.",
        Kostenkriterium.Pflichtspieltage =>
            "Eine Mannschaft hat in einem Zeitraum weniger Spiele als vorgeschrieben (Pflichtspieltage).",
        Kostenkriterium.VereinsinterneSpieleAmAnfang =>
            "Zwei Mannschaften desselben Vereins spielen nicht zu Beginn der Halbrunde gegeneinander. Die Wettspielordnung verlangt das, damit es am Rundenende keine Absprachen gibt.",
        Kostenkriterium.Spieltaglaenge =>
            "Die Spiele eines Spieltags ziehen sich über zu viele Tage.",
        Kostenkriterium.Spieltagueberlappung =>
            "Ein Spieltag überschneidet sich mit dem nächsten.",
        Kostenkriterium.LetzterSpieltagLaenge =>
            "Die Spiele des letzten Spieltags ziehen sich über zu viele Tage. Am Rundenende sollen alle möglichst gleichzeitig spielen.",
        _ =>
            "Der letzte Spieltag überschneidet sich mit dem vorletzten.",
    };

    /// <summary>Das Diagramm, das die Verstöße gegen das Kriterium zeigt, sofern es eines gibt.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Der Teil der Diagramme oder <c>null</c>.</returns>
    public static Diagrammteil? Diagramm(Kostenkriterium k) => k switch
    {
        Kostenkriterium.WechselHeimAuswaerts or Kostenkriterium.UngleichHeimAuswaerts => Diagrammteil.WechselHeimAuswaerts,
        Kostenkriterium.AbstandHeimAuswaerts => Diagrammteil.AbstandHeimAuswaerts,
        Kostenkriterium.Spielverteilung or Kostenkriterium.DreiTageAbstand => Diagrammteil.Spielverteilung,
        Kostenkriterium.ZweiSpieleProWoche or Kostenkriterium.Pflichtspieltage => Diagrammteil.SpieleProWoche,
        Kostenkriterium.Setzliste => Diagrammteil.Setzliste,
        Kostenkriterium.Spieltaglaenge or Kostenkriterium.Spieltagueberlappung
            or Kostenkriterium.LetzterSpieltagLaenge or Kostenkriterium.LetzterSpieltagUeberlappung => Diagrammteil.Spieltage,
        _ => null,
    };

    /// <summary>Wie das Diagramm zu lesen ist, für das Kriterium.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Ein Satz, leer ohne Diagramm.</returns>
    public static string Lesehilfe(Kostenkriterium k) => k switch
    {
        Kostenkriterium.WechselHeimAuswaerts or Kostenkriterium.UngleichHeimAuswaerts =>
            "Je Mannschaft eine Zeile, je Spiel eine Kachel (H = Heim, A = Auswärts). Rot unterstrichen sind Serien ab drei gleichen.",
        Kostenkriterium.AbstandHeimAuswaerts =>
            "Je Mannschaft und Gegner der Abstand zwischen Hin- und Rückspiel; grün ist der gewünschte Abstand.",
        Kostenkriterium.Spielverteilung or Kostenkriterium.DreiTageAbstand =>
            "Jedes Spiel am genauen Tag: dicht nebeneinander liegende Spiele und lange Lücken fallen sofort auf.",
        Kostenkriterium.ZweiSpieleProWoche or Kostenkriterium.Pflichtspieltage =>
            "Wie viele Spiele jede Mannschaft je Woche hat.",
        Kostenkriterium.Setzliste =>
            "Wann die gesetzten Mannschaften aufeinandertreffen – die Duelle der Starken sollen weiter hinten liegen.",
        _ => Diagramm(k) is null ? string.Empty : "Wann jeder Spieltag gespielt wird: Spanne und Überschneidungen.",
    };
}
