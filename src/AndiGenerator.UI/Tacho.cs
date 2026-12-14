// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace AndiGenerator.UI;

/// <summary>
/// Ein Tacho (Halbkreis) für den normalen Modus (Peter, 17.11.2026): wie viel Prozent erfüllt sind, mit dem Wert in der Mitte
/// und einem Strich an der bewiesenen Bestmarke.
/// </summary>
public sealed class Tacho : Control
{
    /// <summary>Definiert die Eigenschaft <see cref="Wert"/>.</summary>
    public static readonly StyledProperty<double> WertProperty = AvaloniaProperty.Register<Tacho, double>(nameof(Wert));

    /// <summary>Definiert die Eigenschaft <see cref="Marke"/>.</summary>
    public static readonly StyledProperty<double> MarkeProperty = AvaloniaProperty.Register<Tacho, double>(nameof(Marke), -1);

    /// <summary>Definiert die Eigenschaft <see cref="MarkeBewiesen"/>.</summary>
    public static readonly StyledProperty<bool> MarkeBewiesenProperty = AvaloniaProperty.Register<Tacho, bool>(nameof(MarkeBewiesen));

    /// <summary>Definiert die Eigenschaft <see cref="Farbe"/>.</summary>
    public static readonly StyledProperty<IBrush?> FarbeProperty = AvaloniaProperty.Register<Tacho, IBrush?>(nameof(Farbe));

    private static readonly IImmutableSolidColorBrush Spur = new ImmutableSolidColorBrush(Color.FromRgb(0xE4, 0xE3, 0xDD));
    private static readonly IImmutableSolidColorBrush Tinte = new ImmutableSolidColorBrush(Color.FromRgb(0x1F, 0x1F, 0x1C));
    private static readonly IImmutableSolidColorBrush Gruen = new ImmutableSolidColorBrush(Color.FromRgb(0x1D, 0x6B, 0x3A));

    static Tacho()
    {
        AffectsRender<Tacho>(WertProperty, MarkeProperty, MarkeBewiesenProperty, FarbeProperty);
    }

    /// <summary>Holt oder setzt den Wert in Prozent (0 bis 100).</summary>
    public double Wert
    {
        get => GetValue(WertProperty);
        set => SetValue(WertProperty, value);
    }

    /// <summary>Holt oder setzt die Bestmarke in Prozent; negativ für keine.</summary>
    public double Marke
    {
        get => GetValue(MarkeProperty);
        set => SetValue(MarkeProperty, value);
    }

    /// <summary>Holt oder setzt einen Wert, der angibt, ob die Bestmarke bewiesen ist (grün und kräftiger).</summary>
    public bool MarkeBewiesen
    {
        get => GetValue(MarkeBewiesenProperty);
        set => SetValue(MarkeBewiesenProperty, value);
    }

    /// <summary>Holt oder setzt die Farbe des Bogens.</summary>
    public IBrush? Farbe
    {
        get => GetValue(FarbeProperty);
        set => SetValue(FarbeProperty, value);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        double breite = Bounds.Width;
        double hoehe = Bounds.Height;
        double dicke = Math.Max(6, Math.Min(breite, hoehe) * 0.14);
        double r = Math.Min((breite / 2) - dicke, hoehe - dicke - 4);
        if (r <= 4)
        {
            return;
        }

        var mitte = new Point(breite / 2, (hoehe / 2) + (r / 2));
        Bogen(context, mitte, r, 0, 100, new Pen(Spur, dicke, lineCap: PenLineCap.Round));
        double wert = Math.Clamp(Wert, 0, 100);
        if (wert > 0.5)
        {
            Bogen(context, mitte, r, 0, wert, new Pen(Farbe ?? Tinte, dicke, lineCap: PenLineCap.Round));
        }

        if (Marke >= 0)
        {
            Point innen = Punkt(mitte, r - (dicke * 0.9), Math.Clamp(Marke, 0, 100));
            Point aussen = Punkt(mitte, r + (dicke * 0.9), Math.Clamp(Marke, 0, 100));
            context.DrawLine(MarkeBewiesen ? new Pen(Gruen, 4, lineCap: PenLineCap.Round) : new Pen(Tinte, 2), innen, aussen);
        }

        var text = new FormattedText(
            string.Create(CultureInfo.GetCultureInfo("de-DE"), $"{Math.Floor(wert):0} %"),
            CultureInfo.GetCultureInfo("de-DE"),
            FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold),
            Math.Max(12, r * 0.42),
            Tinte);
        context.DrawText(text, new Point(mitte.X - (text.Width / 2), mitte.Y - text.Height));
    }

    /// <summary>Punkt auf dem Halbkreis: 0 % links, 100 % rechts.</summary>
    private static Point Punkt(Point mitte, double r, double prozent)
    {
        double winkel = Math.PI * (1 - (prozent / 100));
        return new Point(mitte.X + (r * Math.Cos(winkel)), mitte.Y - (r * Math.Sin(winkel)));
    }

    private static void Bogen(DrawingContext context, Point mitte, double r, double von, double bis, Pen stift)
    {
        var geometrie = new StreamGeometry();
        using (StreamGeometryContext g = geometrie.Open())
        {
            g.BeginFigure(Punkt(mitte, r, von), false);
            g.ArcTo(Punkt(mitte, r, bis), new Size(r, r), 0, false, SweepDirection.Clockwise);
            g.EndFigure(false);
        }

        context.DrawGeometry(null, stift, geometrie);
    }
}
