// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;
using AndiGenerator.Presentation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AndiGenerator.UI;

/// <summary>
/// Die Summenkurve der Seite „Ihr Plan“: gestapelte Flächen, je Ziel eine in seiner Farbe, die wichtigsten unten; darüber als dunkle Linie
/// die Summe, die nur sinkt. Rechts steht, wie viel noch offen ist. Ganz am Anfang sinkt fast alles in Sekunden; die Zeit ist deshalb
/// gestaucht (Wurzel), sonst stünde links nur ein Strich.
/// </summary>
public sealed class Summenkurve : Control
{
    /// <summary>Definiert die Eigenschaft <see cref="Bild"/>.</summary>
    public static readonly StyledProperty<Summenbild?> BildProperty = AvaloniaProperty.Register<Summenkurve, Summenbild?>(nameof(Bild));

    private const double Links = 62;

    private const double Rechts = 112;

    private const double Oben = 10;

    private const double Unten = 22;

    static Summenkurve() => AffectsRender<Summenkurve>(BildProperty);

    /// <summary>Holt oder setzt, was gezeichnet wird.</summary>
    public Summenbild? Bild
    {
        get => GetValue(BildProperty);
        set => SetValue(BildProperty, value);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double breite = Bounds.Width - Links - Rechts;
        double hoehe = Bounds.Height - Oben - Unten;
        if (Bild is not { Zeiten.Count: > 0 } bild || breite <= 0 || hoehe <= 0)
        {
            return;
        }

        TimeSpan beginn = bild.Zeiten[0];
        double dauer = Math.Max(1, (bild.Ende - beginn).TotalSeconds);
        double X(TimeSpan zeit) => Links + (breite * Math.Sqrt(Math.Clamp((zeit - beginn).TotalSeconds / dauer, 0, 1)));
        double Y(double wert) => Oben + (hoehe * (1 - wert));
        var gitter = new Pen(Pinsel.Farbe("Linie"), 1);
        context.DrawLine(gitter, new Point(Links, Y(1)), new Point(Links + breite, Y(1)));
        context.DrawLine(gitter, new Point(Links, Y(0.5)), new Point(Links + breite, Y(0.5)));
        double[] unten = new double[bild.Zeiten.Count];
        foreach (Summenschicht schicht in bild.Schichten)
        {
            double[] oben = [.. unten.Select((u, i) => u + schicht.Werte[i])];
            context.DrawGeometry(Zielfarben.Von(schicht.Farbe), new Pen(Brushes.White, 0.8), Flaeche(unten, oben));
            unten = oben;
        }

        context.DrawGeometry(null, new Pen(Pinsel.Farbe("Tinte"), 2.2), Treppe(unten));
        context.DrawLine(new Pen(Pinsel.Farbe("Grau"), 1), new Point(Links, Y(0)), new Point(Links + breite, Y(0)));
        Text(context, bild.Oben, new Point(Links - 8, Y(1)), "Tinte2", 11.5, FontWeight.Normal, rechtsbuendig: true);
        Text(context, "0", new Point(Links - 8, Y(0)), "Tinte2", 11.5, FontWeight.Normal, rechtsbuendig: true);
        Text(context, bild.Stand, new Point(Links + breite + 10, Math.Clamp(Y(unten[^1]), Oben + 8, Oben + hoehe - 8)), "Tinte", 13, FontWeight.SemiBold, rechtsbuendig: false);
        double y = Oben + hoehe + 12;
        Text(context, "erster Plan", new Point(Links, y), "Tinte2", 11.5, FontWeight.Normal, rechtsbuendig: false);
        Text(context, "jetzt", new Point(Links + breite, y), "Tinte2", 11.5, FontWeight.Normal, rechtsbuendig: true);

        StreamGeometry Flaeche(double[] von, double[] bis)
        {
            var g = new StreamGeometry();
            using StreamGeometryContext c = g.Open();
            c.BeginFigure(new Point(X(bild.Zeiten[0]), Y(bis[0])), true);
            for (int i = 0; i < bis.Length; i++)
            {
                double ende = i + 1 < bis.Length ? X(bild.Zeiten[i + 1]) : Links + breite;
                c.LineTo(new Point(X(bild.Zeiten[i]), Y(bis[i])));
                c.LineTo(new Point(ende, Y(bis[i])));
            }

            for (int i = bis.Length - 1; i >= 0; i--)
            {
                double ende = i + 1 < bis.Length ? X(bild.Zeiten[i + 1]) : Links + breite;
                c.LineTo(new Point(ende, Y(von[i])));
                c.LineTo(new Point(X(bild.Zeiten[i]), Y(von[i])));
            }

            c.EndFigure(true);
            return g;
        }

        StreamGeometry Treppe(double[] werte)
        {
            var g = new StreamGeometry();
            using StreamGeometryContext c = g.Open();
            c.BeginFigure(new Point(X(bild.Zeiten[0]), Y(werte[0])), false);
            for (int i = 0; i < werte.Length; i++)
            {
                c.LineTo(new Point(X(bild.Zeiten[i]), Y(werte[i])));
                c.LineTo(new Point(i + 1 < werte.Length ? X(bild.Zeiten[i + 1]) : Links + breite, Y(werte[i])));
            }

            c.EndFigure(false);
            return g;
        }
    }

    private static void Text(DrawingContext context, string text, Point mitte, string farbe, double groesse, FontWeight dicke, bool rechtsbuendig)
    {
        var t = new FormattedText(text, CultureInfo.GetCultureInfo("de-DE"), FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, dicke), groesse, Pinsel.Farbe(farbe));
        context.DrawText(t, new Point(rechtsbuendig ? mitte.X - t.Width : mitte.X, mitte.Y - (t.Height / 2)));
    }
}
