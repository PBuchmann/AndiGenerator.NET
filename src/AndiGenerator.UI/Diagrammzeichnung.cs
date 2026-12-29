// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Referenz;
using AndiGenerator.Presentation;
using AndiGenerator.Rendering;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AndiGenerator.UI;

/// <summary>
/// Diagramme wie im Original (<c>PaintVerteilung</c>) untereinander; gezeichnet mit dem <see cref="Diagrammzeichner"/>,
/// derselben Routine wie im Ausdruck. Über einer Stelle mit Hinweis (Kreis der Spieltage, Karte der Ausrichter) zeigt sie
/// einen Kasten mit dem Text und hebt verbundene Stellen hervor.
/// </summary>
public sealed class Diagrammzeichnung : Control
{
    /// <summary>Definiert die Eigenschaft <see cref="Daten"/>.</summary>
    public static readonly StyledProperty<Diagrammdaten?> DatenProperty =
        AvaloniaProperty.Register<Diagrammzeichnung, Diagrammdaten?>(nameof(Daten));

    /// <summary>Definiert die Eigenschaft <see cref="Teile"/>.</summary>
    public static readonly StyledProperty<IReadOnlyList<Diagrammteil>?> TeileProperty =
        AvaloniaProperty.Register<Diagrammzeichnung, IReadOnlyList<Diagrammteil>?>(nameof(Teile));

    /// <summary>Definiert die Eigenschaft <see cref="Ziel"/>.</summary>
    public static readonly StyledProperty<Plandiagramm?> ZielProperty =
        AvaloniaProperty.Register<Diagrammzeichnung, Plandiagramm?>(nameof(Ziel));

    /// <summary>Die Kreise der letzten Zeichnung mit ihren Texten.</summary>
    private IReadOnlyList<Diagrammhinweis> hinweise = [];

    /// <summary>Die Nummer der Stelle, deren Hinweis gerade gezeigt wird; −1 = keiner.</summary>
    private int gezeigt = -1;

    static Diagrammzeichnung()
    {
        AffectsRender<Diagrammzeichnung>(DatenProperty, TeileProperty, ZielProperty);
        AffectsMeasure<Diagrammzeichnung>(DatenProperty, TeileProperty);
    }

    /// <summary>Holt oder setzt die darzustellenden Diagrammdaten.</summary>
    public Diagrammdaten? Daten
    {
        get => GetValue(DatenProperty);
        set => SetValue(DatenProperty, value);
    }

    /// <summary>Holt oder setzt die zu zeichnenden Diagramme; <c>null</c> = alle wie im Original.</summary>
    public IReadOnlyList<Diagrammteil>? Teile
    {
        get => GetValue(TeileProperty);
        set => SetValue(TeileProperty, value);
    }

    /// <summary>Holt oder setzt das Ziel der Seite „Ihr Plan“, dessen Farbe die Verstöße bekommen; <c>null</c> = die üblichen Farben.</summary>
    public Plandiagramm? Ziel
    {
        get => GetValue(ZielProperty);
        set => SetValue(ZielProperty, value);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Daten is Diagrammdaten daten)
        {
            var zeichner = new Diagrammzeichner(daten, new AvaloniaZeichenflaeche(context, umsetzung: Farbumsetzung.Fuer(Ziel)), mitTiteln: Teile is not { Count: 1 });
            Zeichnen(zeichner);
            hinweise = zeichner.Hinweise;
            if (gezeigt >= 0 && gezeigt < hinweise.Count)
            {
                Hinweiszeichner.Zeichnen(new AvaloniaZeichenflaeche(context), hinweise[gezeigt], Bounds.Width, Bounds.Height);
            }
        }
        else
        {
            hinweise = [];
        }
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        if (Daten is not Diagrammdaten daten)
        {
            return default;
        }

        Zeichengroesse groesse = Zeichnen(new Diagrammzeichner(daten, null, mitTiteln: Teile is not { Count: 1 }));
        return new Size(groesse.Breite, groesse.Hoehe);
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point p = e.GetPosition(this);
        int neu = -1;
        for (int i = 0; i < hinweise.Count && neu < 0; i++)
        {
            neu = hinweise[i].Trifft(p.X, p.Y) ? i : -1;
        }

        Hinweisen(neu);
    }

    /// <inheritdoc/>
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Hinweisen(-1);
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DatenProperty || change.Property == TeileProperty)
        {
            gezeigt = -1;
        }
    }

    /// <summary>Zeigt den Hinweis einer Stelle (Kasten und Marken werden mit der Zeichnung gezeichnet) oder keinen.</summary>
    private void Hinweisen(int stelle)
    {
        if (stelle != gezeigt)
        {
            gezeigt = stelle;
            InvalidateVisual();
        }
    }

    /// <summary>Zeichnet die gewählten Diagramme untereinander (wie <see cref="Diagrammzeichner.Alles"/>) oder alle.</summary>
    private Zeichengroesse Zeichnen(Diagrammzeichner zeichner)
    {
        if (Teile is not { Count: > 0 } teile)
        {
            return zeichner.Alles();
        }

        double breite = 500;
        double y = -40;
        foreach (Diagrammteil teil in teile)
        {
            Zeichengroesse s = zeichner.Zeichnen(teil, y + 40);
            breite = Math.Max(breite, s.Breite);
            y = s.Hoehe;
        }

        return new Zeichengroesse(breite + 100, y);
    }
}
