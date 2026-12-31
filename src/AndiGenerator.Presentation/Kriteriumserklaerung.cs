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
            "„Zusammen mit“: An einem Heimtag der anderen Mannschaft des Vereins hat diese kein Heimspiel. „Im Wechsel mit“: Beide haben am selben Tag Heimspiel. Spielen beide in derselben Staffel, zählt jeder gemeinsame Spieltag, auch auswärts, außer gegeneinander. Hat die andere Mannschaft mehr Heimtage als diese Heimspiele, lassen sich nicht alle erfüllen.",
        Kostenkriterium.Sperrtermine =>
            "Ein Spiel liegt auf einem Termin, an dem eine der beiden Mannschaften gemeldet hat, dass sie nicht kann (Sperrtermin). Das Spiel muss dann meist verlegt werden. Hier zählen Mannschaften mit wenigen Sperrterminen – ihre Sperrtermine gelten wie bei Meinl als Pflicht.",
        Kostenkriterium.SperrtermineViele =>
            "Ein Spiel liegt auf einem Sperrtermin einer Mannschaft, die mehr als ein Viertel der möglichen Spieltage der Staffel gesperrt hat. So viele Sperrtermine lassen sich nicht alle einhalten – sie zählen deshalb als Wunsch.",
        Kostenkriterium.Ausweichtermine =>
            "Ein Heimspiel liegt auf einem Ausweichtermin – einem Termin, den der Verein nur im Notfall angeboten hat.",
        Kostenkriterium.SechzigKilometerRegel =>
            "Ein Spiel liegt unter der Woche, obwohl der Gast gemeldet hat, dass er bei diesem Gegner nur am Wochenende spielt (60-km-Regel). Hat der Gastgeber dann keinen Heimtermin, geht es nicht anders.",
        Kostenkriterium.DreiTageAbstand =>
            "Zwischen zwei Spielen einer Mannschaft liegt weniger als der Mindestabstand oder, wenn so eingestellt, beide liegen in derselben Woche (Einstellungen, Bereich „Abstände“; vorbelegt nach dem Verband). Das ist anstrengend und schwer zu besetzen.",
        Kostenkriterium.ZweiSpieleProWoche =>
            "Eine Mannschaft spielt zweimal in derselben Woche.",
        Kostenkriterium.Spielverteilung =>
            "Zwischen zwei Spielen einer Mannschaft liegt eine zu lange Pause. Die Spiele sollen sich gleichmäßig über die Runde verteilen. Gezählt werden die Tage über 14 (in kleinen Klassen über dem mittleren Abstand der Spiele), auch in den Ferien, aber nicht zwischen Vor- und Rückrunde.",
        Kostenkriterium.Heimkoppel =>
            "Ein Heimkoppeltermin, den der Verein in click-TT als „unbedingt“ gemeldet hat (zwei Heimspiele am selben Tag), wurde nicht eingeplant. Ein Doppelwochenende (Samstag und Sonntag je ein Heimspiel) erfüllt ihn nicht.",
        Kostenkriterium.HeimkoppelWennMoeglich =>
            "Ein Heimkoppeltermin, den der Verein nur „wenn möglich“ gemeldet hat (zwei Heimspiele am selben Tag), wurde nicht eingeplant. Ein Doppelwochenende erfüllt ihn nicht. Das ist ein Wunsch, kein Muss – deshalb ist es nur ein Kann-Kriterium.",
        Kostenkriterium.Auswaertskoppel =>
            "Ein Wunsch, gemeinsam auswärts zu fahren (Auswärtskoppel, z. B. Fahrgemeinschaft zu zwei Gegnern am selben Ort), wurde nicht erfüllt.",
        Kostenkriterium.UngleichHeimAuswaerts =>
            "Eine Mannschaft hat in Vor- und Rückrunde verschieden viele Heimspiele oder weicht von den Vorgaben zum Heimrecht ab.",
        Kostenkriterium.WechselHeimAuswaerts =>
            "Eine Mannschaft spielt mehrmals hintereinander zu Hause oder auswärts; drei in Folge zählen mehr als zwei. Ideal wechseln sich Heim und Auswärts ab – wie ein Schachbrett im Diagramm. Ganz ohne Doppel geht es bei gerader Mannschaftszahl nicht.",
        Kostenkriterium.WechselFenster =>
            "Heim- und Auswärtsspiele sollen sich abwechseln. Je nach Klasse zählt das Programm streng – jedes weitere Heim- oder Auswärtsspiel in Folge zählt 1 (ab dem dritten kommt es bei „Lange Heim-/Auswärtsserien“ dazu) – oder, bei vielen Koppelterminen, im Fenster: Innerhalb von fünf Kalenderwochen darf eine Mannschaft höchstens einen Termin mehr von einer Art haben. Gekoppelte Spiele zählen als ein Termin. Ganz ohne Doppel geht es bei gerader Mannschaftszahl nicht.",
        Kostenkriterium.WechselSerie =>
            "Eine Mannschaft spielt mindestens dreimal hintereinander zu Hause oder auswärts. Spielfreie Wochen und die Winterpause unterbrechen die Serie nicht, gekoppelte Spiele zählen als eines. Das dritte Spiel in Folge kostet 1, jedes weitere eins mehr: drei in Folge 1, vier 3, fünf 6. Beim „Besten Plan“ in Klassen mit Koppelterminen (nicht beim RTTVR) zählt wie im Meinl-Generator auch ein Heimspiel nach zwei Heimspielen an einem Tag, und jedes Spiel einer Serie kostet 1.",
        Kostenkriterium.AbstandHeimAuswaerts =>
            "Hin- und Rückspiel gegen einen Gegner liegen weiter oder weniger weit auseinander als bei den übrigen Gegnern der Mannschaft. Ideal ist überall derselbe Abstand – die Rückrunde bringt die Gegner in derselben Reihenfolge wie die Vorrunde. Gezählt wird je Mannschaft die größte Abweichung in Spielen.",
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

    /// <summary>
    /// Was „weniger Verstöße“ bei dem Kriterium für den Klassenleiter heißt (Peter, 15.11.2026: keine internen Begriffe wie
    /// „herausfordern“) – Knopf und Name der Variante.
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Z. B. „Weniger Wechselverletzungen“.</returns>
    public static string Weniger(Kostenkriterium k) => k switch
    {
        Kostenkriterium.Hallenbelegung => "Weniger überbelegte Hallen",
        Kostenkriterium.ParalleleSpiele => "Weniger parallele Spiele",
        Kostenkriterium.GleicheHeimtermine => "„Zusammen/im Wechsel mit“ öfter erfüllt",
        Kostenkriterium.Sperrtermine => "Weniger Spiele an Sperrterminen",
        Kostenkriterium.SperrtermineViele => "Weniger Spiele an Sperrterminen (viele)",
        Kostenkriterium.Ausweichtermine => "Weniger Spiele an Ausweichterminen",
        Kostenkriterium.SechzigKilometerRegel => "Weniger weite Fahrten unter der Woche",
        Kostenkriterium.DreiTageAbstand => "Weniger Spiele unter dem Mindestabstand",
        Kostenkriterium.ZweiSpieleProWoche => "Weniger Wochen mit 2 Spielen",
        Kostenkriterium.Spielverteilung => "Gleichmäßiger verteilte Spiele",
        Kostenkriterium.Heimkoppel => "Mehr Heimkoppeltermine (unbedingt)",
        Kostenkriterium.HeimkoppelWennMoeglich => "Mehr Heimkoppeltermine (wenn möglich)",
        Kostenkriterium.Auswaertskoppel => "Mehr gemeinsame Auswärtsfahrten",
        Kostenkriterium.UngleichHeimAuswaerts => "Ausgeglichenere Halbrunden",
        Kostenkriterium.WechselHeimAuswaerts => "Weniger Wechselverletzungen",
        Kostenkriterium.WechselFenster => "Heim und Auswärts öfter im Wechsel",
        Kostenkriterium.WechselSerie => "Kürzere Heim- und Auswärtsserien",
        Kostenkriterium.AbstandHeimAuswaerts => "Gleichmäßiger Abstand zwischen Hin- und Rückspiel",
        Kostenkriterium.Setzliste => "Spitzenspiele später",
        Kostenkriterium.Pflichtspieltage => "Pflichtspieltage besser einhalten",
        Kostenkriterium.VereinsinterneSpieleAmAnfang => "Vereinsinterne Spiele früher",
        Kostenkriterium.Spieltaglaenge => "Kürzere Spieltage",
        Kostenkriterium.Spieltagueberlappung => "Weniger überlappende Spieltage",
        Kostenkriterium.LetzterSpieltagLaenge => "Kürzerer letzter Spieltag",
        _ => "Weniger Überlappung am letzten Spieltag",
    };

    /// <summary>
    /// Das Problem in einfachen Worten mit Anzahl, z. B. „2 × Halle überbelegt“ (Peter, 17.11.2026: Klassenleiter verstehen
    /// konkrete Probleme, nicht „Pflicht“ und „Wünsche“).
    /// </summary>
    /// <param name="k">Das Kriterium.</param>
    /// <param name="n">Die Anzahl der Verstöße.</param>
    /// <returns>Der Text.</returns>
    public static string Problem(Kostenkriterium k, int n) =>
        string.Create(System.Globalization.CultureInfo.GetCultureInfo("de-DE"), $"{n} × {(k == Kostenkriterium.Spielverteilung ? "zu lange Spielpause" : Gezaehlt(k))}");

    /// <summary>Was die Zahl eines Kriteriums zählt, z. B. „zwei Spiele in einer Woche“ (ein Verstoß).</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Der Text.</returns>
    public static string Gezaehlt(Kostenkriterium k) => k switch
    {
        Kostenkriterium.Hallenbelegung => "Halle überbelegt",
        Kostenkriterium.ParalleleSpiele => "Nachbarmannschaften eines Vereins am selben Tag",
        Kostenkriterium.GleicheHeimtermine => "„zusammen/im Wechsel mit“ nicht erfüllt",
        Kostenkriterium.Sperrtermine or Kostenkriterium.SperrtermineViele => "Spiel auf einem Sperrtermin",
        Kostenkriterium.Ausweichtermine => "Heimspiel auf einem Ausweichtermin",
        Kostenkriterium.SechzigKilometerRegel => "weite Fahrt (über 60 km) unter der Woche",
        Kostenkriterium.DreiTageAbstand => "zwei Spiele unter dem Mindestabstand",
        Kostenkriterium.ZweiSpieleProWoche => "zwei Spiele in einer Woche",
        Kostenkriterium.Spielverteilung => "Tage, um die Pausen zwischen zwei Spielen zu lang sind",
        Kostenkriterium.Heimkoppel => "gemeldetes Doppelheimspiel (unbedingt) nicht eingeplant",
        Kostenkriterium.HeimkoppelWennMoeglich => "gewünschtes Doppelheimspiel (wenn möglich) nicht eingeplant",
        Kostenkriterium.Auswaertskoppel => "gemeinsame Auswärtsfahrt nicht erfüllt",
        Kostenkriterium.UngleichHeimAuswaerts => "ungleich viele Heimspiele in Vor- und Rückrunde",
        Kostenkriterium.WechselHeimAuswaerts => "kein Wechsel von Heim- und Auswärtsspiel",
        Kostenkriterium.WechselFenster => "Heim- oder Auswärtsspiel ohne Wechsel",
        Kostenkriterium.WechselSerie => "lange Serie nur zu Hause oder nur auswärts",
        Kostenkriterium.AbstandHeimAuswaerts => "Hin- und Rückspiel ungleich weit auseinander",
        Kostenkriterium.Setzliste => "starke Mannschaften zu früh gegeneinander",
        Kostenkriterium.Pflichtspieltage => "zu wenige Spiele in einem vorgeschriebenen Zeitraum",
        Kostenkriterium.VereinsinterneSpieleAmAnfang => "vereinsinternes Spiel nicht am Rundenanfang",
        Kostenkriterium.Spieltaglaenge => "Spieltag zieht sich zu lange hin",
        Kostenkriterium.Spieltagueberlappung => "Spieltage überschneiden sich",
        Kostenkriterium.LetzterSpieltagLaenge => "letzter Spieltag zieht sich zu lange hin",
        _ => "letzter Spieltag überschneidet sich mit dem vorletzten",
    };

    /// <summary>Was gut gelöst ist, wenn das Kriterium keine Verstöße hat, z. B. „Alle Hallen passen“ (Peter, 17.11.2026).</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Der Satz.</returns>
    public static string Erfuellt(Kostenkriterium k) => k switch
    {
        Kostenkriterium.Hallenbelegung => "Alle Hallen passen",
        Kostenkriterium.ParalleleSpiele => "Keine Nachbarmannschaften eines Vereins am selben Tag",
        Kostenkriterium.GleicheHeimtermine => "„Zusammen mit“ und „im Wechsel mit“ eingehalten",
        Kostenkriterium.Sperrtermine or Kostenkriterium.SperrtermineViele => "Kein Spiel auf einem Sperrtermin",
        Kostenkriterium.Ausweichtermine => "Kein Heimspiel auf einem Ausweichtermin",
        Kostenkriterium.SechzigKilometerRegel => "Weite Fahrten nur am Wochenende",
        Kostenkriterium.DreiTageAbstand => "Nie zwei Spiele unter dem Mindestabstand",
        Kostenkriterium.ZweiSpieleProWoche => "Nie zwei Spiele in einer Woche",
        Kostenkriterium.Spielverteilung => "Keine zu langen Spielpausen",
        Kostenkriterium.Heimkoppel => "Alle gemeldeten Doppelheimspiele eingeplant",
        Kostenkriterium.HeimkoppelWennMoeglich => "Alle gewünschten Doppelheimspiele eingeplant",
        Kostenkriterium.Auswaertskoppel => "Alle gemeinsamen Auswärtsfahrten erfüllt",
        Kostenkriterium.UngleichHeimAuswaerts => "Heimspiele in Vor- und Rückrunde gleich verteilt",
        Kostenkriterium.WechselHeimAuswaerts => "Heim- und Auswärtsspiele wechseln sich immer ab",
        Kostenkriterium.WechselFenster => "Heim und Auswärts wechseln sich überall ab",
        Kostenkriterium.WechselSerie => "Keine langen Heim- oder Auswärtsserien",
        Kostenkriterium.AbstandHeimAuswaerts => "Hin- und Rückspiele gut verteilt",
        Kostenkriterium.Setzliste => "Starke Mannschaften treffen sich erst spät",
        Kostenkriterium.Pflichtspieltage => "Vorgeschriebene Spiele je Zeitraum eingehalten",
        Kostenkriterium.VereinsinterneSpieleAmAnfang => "Vereinsinterne Spiele am Rundenanfang",
        Kostenkriterium.Spieltaglaenge => "Spieltage kompakt",
        Kostenkriterium.Spieltagueberlappung => "Spieltage überschneiden sich nicht",
        Kostenkriterium.LetzterSpieltagLaenge => "Letzter Spieltag kompakt",
        _ => "Letzter Spieltag ohne Überschneidung",
    };

    /// <summary>
    /// Wie wichtig ein Kriterium ist, für den Klassenleiter (Peter, 26.11.2026): „Pflicht“, „Wunsch der Vereine“ oder
    /// „Feinschliff“.
    /// </summary>
    /// <param name="stufe">Die Stufe.</param>
    /// <returns>Das Wort.</returns>
    public static string Stufenwort(Stufe stufe) => stufe switch
    {
        Stufe.A => "Pflicht",
        Stufe.B => "Wunsch der Vereine",
        _ => "Feinschliff",
    };

    /// <summary>Das Ziel eines Kriteriums als kurze Überschrift, z. B. „Heim und Auswärts im Wechsel“ (Peter, 26.11.2026).</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Die Überschrift.</returns>
    public static string Ziel(Kostenkriterium k) => k switch
    {
        Kostenkriterium.Hallenbelegung => "Genug Platz in jeder Halle",
        Kostenkriterium.ParalleleSpiele => "Mannschaften eines Vereins nicht am selben Tag",
        Kostenkriterium.GleicheHeimtermine => "Zusammen oder im Wechsel mit einer anderen Mannschaft, wo gewünscht",
        Kostenkriterium.Sperrtermine => "Keine Spiele an gesperrten Terminen",
        Kostenkriterium.SperrtermineViele => "Keine Spiele an gesperrten Terminen (viele)",
        Kostenkriterium.Ausweichtermine => "Heimspiele an Wunschterminen statt Ausweichterminen",
        Kostenkriterium.SechzigKilometerRegel => "Weite Fahrten nur am Wochenende",
        Kostenkriterium.DreiTageAbstand => "Nicht zwei Spiele kurz nacheinander",
        Kostenkriterium.ZweiSpieleProWoche => "Nur ein Spiel pro Woche",
        Kostenkriterium.Spielverteilung => "Gleichmäßig über die Saison verteilt",
        Kostenkriterium.Heimkoppel => "Gemeldete Doppelheimspiele",
        Kostenkriterium.HeimkoppelWennMoeglich => "Doppelheimspiele, wo gewünscht",
        Kostenkriterium.Auswaertskoppel => "Gemeinsame Auswärtsfahrten",
        Kostenkriterium.UngleichHeimAuswaerts => "Heimspiele gerecht auf Vor- und Rückrunde",
        Kostenkriterium.WechselHeimAuswaerts => "Heim und Auswärts im Wechsel",
        Kostenkriterium.WechselFenster => "Heim und Auswärts im Wechsel",
        Kostenkriterium.WechselSerie => "Keine langen Serien zu Hause oder auswärts",
        Kostenkriterium.AbstandHeimAuswaerts => "Hin- und Rückspiel gleich weit auseinander",
        Kostenkriterium.Setzliste => "Spitzenspiele am Ende",
        Kostenkriterium.Pflichtspieltage => "Vorgeschriebene Spiele je Zeitraum",
        Kostenkriterium.VereinsinterneSpieleAmAnfang => "Vereinsinterne Spiele am Rundenanfang",
        _ => Erfuellt(k),
    };

    /// <summary>Wie wichtig ein Kriterium ist, in einem Wort: „Muss“, „Soll“ oder „Kann“ (statt Stufe A, B, C).</summary>
    /// <param name="stufe">Die Stufe.</param>
    /// <returns>Das Wort.</returns>
    public static string Gewicht(Stufe stufe) => stufe switch
    {
        Stufe.A => "Muss",
        Stufe.B => "Soll",
        _ => "Kann",
    };

    /// <summary>Das Diagramm, das die Verstöße gegen das Kriterium zeigt, sofern es eines gibt.</summary>
    /// <param name="k">Das Kriterium.</param>
    /// <returns>Der Teil der Diagramme oder <c>null</c>.</returns>
    public static Diagrammteil? Diagramm(Kostenkriterium k) => k switch
    {
        Kostenkriterium.WechselHeimAuswaerts or Kostenkriterium.UngleichHeimAuswaerts or Kostenkriterium.WechselFenster or Kostenkriterium.WechselSerie => Diagrammteil.WechselHeimAuswaerts,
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
        Kostenkriterium.WechselHeimAuswaerts or Kostenkriterium.UngleichHeimAuswaerts or Kostenkriterium.WechselFenster or Kostenkriterium.WechselSerie =>
            "Je Mannschaft eine Zeile, je Spiel eine Kachel (H = Heim, A = Auswärts). Unterstrichen sind Serien ab drei gleichen.",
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
