// SPDX-FileCopyrightText: 2017 Andreas Hofmann
// SPDX-FileCopyrightText: 2026 Peter Buchmann
// SPDX-License-Identifier: GPL-3.0-only

using AndiGenerator.Engine.Inseln;
using AndiGenerator.Presentation;
using AndiGenerator.Rendering;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AndiGenerator.UI;

/// <summary>
/// Die Saisonmatrix (Peter, 28.11.2026), gezeichnet mit dem <see cref="Saisonmatrixzeichner"/> in die verfügbare Breite. Über
/// einer Zelle zeigt sie einen Kasten mit den Spielen der Woche und allen Verstößen daran.
/// </summary>
public sealed class Saisonmatrixzeichnung : Control
{
    /// <summary>Definiert die Eigenschaft <see cref="Matrix"/>.</summary>
    public static readonly StyledProperty<Saisonmatrix?> MatrixProperty =
        AvaloniaProperty.Register<Saisonmatrixzeichnung, Saisonmatrix?>(nameof(Matrix));

    /// <summary>Definiert die Eigenschaft <see cref="Farben"/>.</summary>
    public static readonly StyledProperty<IReadOnlyDictionary<Kostenkriterium, Zielfarbe>?> FarbenProperty =
        AvaloniaProperty.Register<Saisonmatrixzeichnung, IReadOnlyDictionary<Kostenkriterium, Zielfarbe>?>(nameof(Farben));

    private IReadOnlyList<Diagrammhinweis> hinweise = [];
    private int gezeigt = -1;

    static Saisonmatrixzeichnung()
    {
        AffectsRender<Saisonmatrixzeichnung>(MatrixProperty, FarbenProperty);
        AffectsMeasure<Saisonmatrixzeichnung>(MatrixProperty);
    }

    /// <summary>Holt oder setzt die Matrix.</summary>
    public Saisonmatrix? Matrix
    {
        get => GetValue(MatrixProperty);
        set => SetValue(MatrixProperty, value);
    }

    /// <summary>Holt oder setzt die Farben der Ziele; <c>null</c> = nach dem Gewicht.</summary>
    public IReadOnlyDictionary<Kostenkriterium, Zielfarbe>? Farben
    {
        get => GetValue(FarbenProperty);
        set => SetValue(FarbenProperty, value);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Matrix is not Saisonmatrix matrix)
        {
            hinweise = [];
            return;
        }

        var flaeche = new AvaloniaZeichenflaeche(context);
        var zeichner = new Saisonmatrixzeichner(matrix, flaeche, Farben is { } farben ? k => Farbumsetzung.Ton(farben.TryGetValue(k, out Zielfarbe z) ? z : new Zielfarbe(Zielart.Feinschliff, 0)) : null);
        zeichner.Zeichnen(Bounds.Width);
        hinweise = zeichner.Hinweise;
        if (gezeigt >= 0 && gezeigt < hinweise.Count)
        {
            Hinweiszeichner.Zeichnen(flaeche, hinweise[gezeigt], Bounds.Width, Bounds.Height);
        }
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        if (Matrix is not Saisonmatrix matrix)
        {
            return default;
        }

        Zeichengroesse groesse = new Saisonmatrixzeichner(matrix, null).Zeichnen(availableSize.Width);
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
        if (change.Property == MatrixProperty)
        {
            gezeigt = -1;
        }
    }

    private void Hinweisen(int stelle)
    {
        if (stelle != gezeigt)
        {
            gezeigt = stelle;
            InvalidateVisual();
        }
    }
}
