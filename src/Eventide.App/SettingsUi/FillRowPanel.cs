using Avalonia;
using Avalonia.Controls;

namespace Eventide.App.SettingsUi;

/// <summary>
/// Lays the children out in rows like a WrapPanel, but stretches every row to the full width:
/// the free space is shared equally, so the last element ends flush with the right edge (pause chips).
/// </summary>
public sealed class FillRowPanel : Panel
{
    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<FillRowPanel, double>(nameof(Spacing), 8);

    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    static FillRowPanel() => AffectsMeasure<FillRowPanel>(SpacingProperty);

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
        {
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
        }

        var rows = Rows(availableSize.Width);
        var height = rows.Sum(r => r.Height) + (Spacing * Math.Max(0, rows.Count - 1));
        var width = double.IsInfinity(availableSize.Width) ? rows.Select(r => r.Width).DefaultIfEmpty(0).Max() : availableSize.Width;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var y = 0.0;
        var rows = Rows(finalSize.Width);
        var previousExtra = 0.0;
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var extra = row.Items.Count > 0 ? Math.Max(0, finalSize.Width - row.Width) / row.Items.Count : 0;

            // Wrapped last row: same growth as the row above instead of stretching a few chips over the full width.
            if (i > 0 && i == rows.Count - 1)
            {
                extra = Math.Min(extra, previousExtra);
            }

            previousExtra = extra;
            var x = 0.0;
            foreach (var child in row.Items)
            {
                var w = child.DesiredSize.Width + extra;
                child.Arrange(new Rect(x, y, w, row.Height));
                x += w + Spacing;
            }

            y += row.Height + Spacing;
        }

        return finalSize;
    }

    private List<Row> Rows(double width)
    {
        var rows = new List<Row>();
        var current = new Row();
        foreach (var child in Children.Where(c => c.IsVisible))
        {
            var w = child.DesiredSize.Width;
            var needed = current.Items.Count == 0 ? w : current.Width + Spacing + w;
            if (current.Items.Count > 0 && needed > width)
            {
                rows.Add(current);
                current = new Row();
                needed = w;
            }

            current.Items.Add(child);
            current.Width = needed;
            current.Height = Math.Max(current.Height, child.DesiredSize.Height);
        }

        if (current.Items.Count > 0)
        {
            rows.Add(current);
        }

        return rows;
    }

    private sealed class Row
    {
        public List<Control> Items { get; } = [];

        public double Width { get; set; }

        public double Height { get; set; }
    }
}
