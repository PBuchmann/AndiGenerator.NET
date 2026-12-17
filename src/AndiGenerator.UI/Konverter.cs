// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using AndiGenerator.Engine.Referenz;
using AndiGenerator.Presentation;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace AndiGenerator.UI;

/// <summary>Wertkonverter für die Views.</summary>
public static class Konverter
{
    // Farben aus Stil.axaml (Gut, Schlecht, Grau, Akzent, Tinte), damit Konverter und Oberfläche zusammenpassen.
    private static readonly IImmutableSolidColorBrush Gut = new ImmutableSolidColorBrush(Color.FromRgb(0x1D, 0x6B, 0x3A));
    private static readonly IImmutableSolidColorBrush Schlecht = new ImmutableSolidColorBrush(Color.FromRgb(0xB4, 0x23, 0x18));
    private static readonly IImmutableSolidColorBrush Warnung = new ImmutableSolidColorBrush(Color.FromRgb(0xB5, 0x6A, 0x00));
    private static readonly IImmutableSolidColorBrush Grau = new ImmutableSolidColorBrush(Color.FromRgb(0x5B, 0x64, 0x70));
    private static readonly IImmutableSolidColorBrush Tinte = new ImmutableSolidColorBrush(Color.FromRgb(0x1B, 0x1F, 0x24));
    private static readonly IImmutableSolidColorBrush AkzentHell = new ImmutableSolidColorBrush(Color.FromRgb(0xE6, 0xEE, 0xF8));
    private static readonly IImmutableSolidColorBrush AkzentDunkel = new ImmutableSolidColorBrush(Color.FromRgb(0x16, 0x4A, 0x84));
    private static readonly IImmutableSolidColorBrush ProblemHell = new ImmutableSolidColorBrush(Color.FromRgb(0xFB, 0xED, 0xEB));
    private static readonly IImmutableSolidColorBrush ProblemDunkel = new ImmutableSolidColorBrush(Color.FromRgb(0x7A, 0x1A, 0x12));
    private static readonly IImmutableSolidColorBrush WarnungHell = new ImmutableSolidColorBrush(Color.FromRgb(0xFB, 0xF1, 0xDC));
    private static readonly IImmutableSolidColorBrush WarnungDunkel = new ImmutableSolidColorBrush(Color.FromRgb(0x6E, 0x44, 0x00));
    private static readonly IImmutableSolidColorBrush GrauHell = new ImmutableSolidColorBrush(Color.FromRgb(0xF0, 0xEF, 0xEA));
    private static readonly IImmutableSolidColorBrush GutHell = new ImmutableSolidColorBrush(Color.FromRgb(0xE4, 0xF1, 0xE8));
    private static readonly IImmutableSolidColorBrush Akzent = new ImmutableSolidColorBrush(Color.FromRgb(0x1F, 0x4F, 0xB0));
    private static readonly IImmutableSolidColorBrush Mehr = new ImmutableSolidColorBrush(Color.FromRgb(0xA8, 0x4A, 0x0A));
    private static readonly IImmutableSolidColorBrush Bester = new ImmutableSolidColorBrush(Color.FromRgb(0xE3, 0xEA, 0xFA));

    /// <summary>
    /// Holt die Farbe eines Vergleichs im normalen Modus (Peter, 15.11.2026): weniger Verstöße blau, mehr orange – Farben, die sich
    /// auch in der Helligkeit unterscheiden.
    /// </summary>
    public static IValueConverter BesserFarbe { get; } = new FuncValueConverter<bool, IBrush>(besser => besser ? Akzent : Mehr);

    /// <summary>Holt den Hintergrund des besten Werts einer Zeile der Variantentabelle.</summary>
    public static IValueConverter BesterHintergrund { get; } = new FuncValueConverter<bool, IBrush>(bester => bester ? Bester : Brushes.Transparent);

    /// <summary>Holt den Rahmen der empfohlenen Variante.</summary>
    public static IValueConverter Rahmen { get; } = new FuncValueConverter<bool, Thickness>(an => an ? new Thickness(2) : new Thickness(0));

    /// <summary>Holt den Hintergrund der Marke einer Variante (empfohlen: Akzent).</summary>
    public static IValueConverter MarkeHintergrund { get; } = new FuncValueConverter<bool, IBrush>(empfohlen => empfohlen ? Akzent : GrauHell);

    /// <summary>Holt die Schrift der Marke einer Variante.</summary>
    public static IValueConverter MarkeSchrift { get; } = new FuncValueConverter<bool, IBrush>(empfohlen => empfohlen ? Brushes.White : Grau);

    /// <summary>Holt die Farbe des Urteils: grün, wenn es gut ist, sonst dunkel.</summary>
    public static IValueConverter UrteilFarbe { get; } = new FuncValueConverter<bool, IBrush>(gut => gut
        ? new ImmutableSolidColorBrush(Color.FromRgb(0x1E, 0x56, 0x31))
        : new ImmutableSolidColorBrush(Color.FromRgb(0x1F, 0x1F, 0x1C)));

    /// <summary>Holt die Farbe des Punkts vor einem Problem: schwer rot, mittel orange, leicht grau.</summary>
    public static IValueConverter GewichtFarbe { get; } = new FuncValueConverter<Stufe, IBrush>(stufe => stufe switch
    {
        Stufe.A => new ImmutableSolidColorBrush(Color.FromRgb(0xC0, 0x39, 0x2B)),
        Stufe.B => new ImmutableSolidColorBrush(Color.FromRgb(0xD9, 0x8C, 0x1F)),
        _ => new ImmutableSolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x92)),
    });

    /// <summary>Holt die Farbe zum Zustand eines Qualitätskriteriums (grün, orange, rot).</summary>
    public static IValueConverter ZustandFarbe { get; } = new FuncValueConverter<Qualitaetszustand, IBrush>(z => z switch
    {
        Qualitaetszustand.Erfuellt => Gut,
        Qualitaetszustand.PflichtVerletzt => Schlecht,
        _ => Warnung,
    });

    /// <summary>Holt das Symbol zum Zustand eines Qualitätskriteriums.</summary>
    public static IValueConverter ZustandSymbol { get; } = new FuncValueConverter<Qualitaetszustand, string>(z => z switch
    {
        Qualitaetszustand.Erfuellt => "✓",
        Qualitaetszustand.PflichtVerletzt => "✗",
        _ => "!",
    });

    /// <summary>Holt die Farbe des Spielraums einer Stufe (grün: Optimum erreicht, orange: noch besser möglich, sonst grau).</summary>
    public static IValueConverter SpielraumFarbe { get; } = new FuncValueConverter<Spielraumzustand, IBrush>(z => z switch
    {
        Spielraumzustand.Bestmoeglich => Gut,
        Spielraumzustand.Offen => Warnung,
        _ => Grau,
    });

    /// <summary>Holt den hellen Hintergrund der Marke einer Stufe im normalen Modus (Muss rot, Soll orange, Güte blau).</summary>
    public static IValueConverter StufeHell { get; } = new FuncValueConverter<Engine.Inseln.Stufe, IBrush>(s => s switch
    {
        Engine.Inseln.Stufe.A => ProblemHell,
        Engine.Inseln.Stufe.B => WarnungHell,
        _ => AkzentHell,
    });

    /// <summary>Holt die Schrift der Marke einer Stufe im normalen Modus.</summary>
    public static IValueConverter StufeDunkel { get; } = new FuncValueConverter<Engine.Inseln.Stufe, IBrush>(s => s switch
    {
        Engine.Inseln.Stufe.A => ProblemDunkel,
        Engine.Inseln.Stufe.B => WarnungDunkel,
        _ => AkzentDunkel,
    });

    /// <summary>Gets einen Pfad aus seiner Schreibweise (Verlaufskurve der Kacheln), oder <c>null</c>.</summary>
    public static IValueConverter Pfad { get; } = new FuncValueConverter<string?, Geometry?>(text => string.IsNullOrEmpty(text) ? null : Geometry.Parse(text));

    /// <summary>Holt, ob eine Zahl negativ ist (z. B. Differenz: besser).</summary>
    public static IValueConverter IstNegativ { get; } = new FuncValueConverter<int, bool>(r => r < 0);

    /// <summary>Holt, ob eine Zahl positiv ist (z. B. Differenz: schlechter).</summary>
    public static IValueConverter IstPositiv { get; } = new FuncValueConverter<int, bool>(r => r > 0);

    /// <summary>Holt die Schriftstärke: fett für <c>true</c>.</summary>
    public static IValueConverter Fett { get; } = new FuncValueConverter<bool, FontWeight>(fett => fett ? FontWeight.SemiBold : FontWeight.Normal);

    /// <summary>Holt die Breite eines Anteils (0 bis 100) an einer Leiste, deren Breite der Parameter angibt.</summary>
    public static IValueConverter Anteilsbreite { get; } = new FuncValueConverter<double?, object?, double>((anteil, breite) =>
        Math.Clamp(anteil ?? 0, 0, 100) / 100 * (breite is null ? 100 : Convert.ToDouble(breite, System.Globalization.CultureInfo.InvariantCulture)));

    /// <summary>Holt die Farbe der Zusammenfassung (grün, wenn die Pflichtstufe erfüllt ist, sonst rot).</summary>
    public static IValueConverter PflichtFarbe { get; } = new FuncValueConverter<bool, IBrush>(erfuellt => erfuellt ? Gut : Schlecht);

    /// <summary>Holt die Schriftstärke einer Meldungszeile (Mannschaftsnamen fett).</summary>
    public static IValueConverter MeldungGewicht { get; } = new FuncValueConverter<bool, FontWeight>(ueberschrift => ueberschrift ? FontWeight.SemiBold : FontWeight.Normal);

    /// <summary>Holt einen Vergleich mit dem Konverterparameter (z. B. aktive Ansicht = „Kosten“) für die Hervorhebung links.</summary>
    public static IValueConverter Gleich { get; } =
        new FuncValueConverter<string, string, bool>((wert, vergleich) => string.Equals(wert, vergleich, StringComparison.Ordinal));

    /// <summary>Holt den Namen eines Spiellokals an einem Termin: leer = das Standardspiellokal der Mannschaft.</summary>
    public static IValueConverter Spiellokal { get; } =
        new FuncValueConverter<string?, string>(nummer => string.IsNullOrEmpty(nummer) ? "Standard" : "Spiellokal " + nummer);

    /// <summary>Holt den Namen des Standardspiellokals: leer = der Verein spielt nur in einem Spiellokal.</summary>
    public static IValueConverter Standardlokal { get; } =
        new FuncValueConverter<string?, string>(nummer => string.IsNullOrEmpty(nummer) ? "nur eines" : "Spiellokal " + nummer);

    /// <summary>Holt die Skalierung einer vergrößerbaren Ansicht zu ihrem Zoomfaktor (für <c>LayoutTransformControl</c>).</summary>
    public static IValueConverter Skalierung { get; } = new FuncValueConverter<double, ITransform>(faktor => new ScaleTransform(faktor, faktor));

    /// <summary>Holt den Hintergrund einer hervorgehobenen Terminwunschzeile bzw. Statusmarke (ocker, rot, grün).</summary>
    public static IValueConverter WunschHintergrund { get; } = new FuncValueConverter<Terminwunschfarbe, IBrush>(farbe => farbe switch
    {
        Terminwunschfarbe.Gelb => WarnungHell,
        Terminwunschfarbe.Rot => ProblemHell,
        Terminwunschfarbe.Gruen => GutHell,
        _ => Brushes.Transparent,
    });

    /// <summary>Holt die Schrift einer hervorgehobenen Terminwunschzeile bzw. Statusmarke (dunkle Töne passend zum Hintergrund).</summary>
    public static IValueConverter WunschSchrift { get; } = new FuncValueConverter<Terminwunschfarbe, IBrush>(farbe => farbe switch
    {
        Terminwunschfarbe.Gelb => WarnungDunkel,
        Terminwunschfarbe.Rot => ProblemDunkel,
        Terminwunschfarbe.Gruen => Gut,
        _ => Tinte,
    });

    /// <summary>Holt den Innenabstand einer Zeile der Terminwunsch-Karte (hervorgehoben: wie ein Chip).</summary>
    public static IValueConverter EintragAbstand { get; } =
        new FuncValueConverter<bool, Thickness>(hervorgehoben => hervorgehoben ? new Thickness(8, 3) : new Thickness(0, 1));

    /// <summary>Holt den Hintergrund eines Hinweis-Chips im Terminplan (rot, ocker, blau, grau).</summary>
    public static IValueConverter HinweisHintergrund { get; } = new FuncValueConverter<Hinweisart, IBrush>(art => art switch
    {
        Hinweisart.Problem => ProblemHell,
        Hinweisart.Warnung => WarnungHell,
        Hinweisart.Info => AkzentHell,
        _ => GrauHell,
    });

    /// <summary>Holt die Schriftfarbe eines Hinweis-Chips im Terminplan.</summary>
    public static IValueConverter HinweisSchrift { get; } = new FuncValueConverter<Hinweisart, IBrush>(art => art switch
    {
        Hinweisart.Problem => ProblemDunkel,
        Hinweisart.Warnung => WarnungDunkel,
        Hinweisart.Info => AkzentDunkel,
        _ => Grau,
    });
}
