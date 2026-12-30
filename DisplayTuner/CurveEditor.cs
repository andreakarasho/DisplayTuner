using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace DisplayTuner;

/// <summary>Curva dei toni: clic per aggiungere un punto, trascina per spostarlo, clic destro o Canc per toglierlo.</summary>
sealed class CurveEditor : FrameworkElement
{
    private List<CurvePoint> _points = [.. ColorSettings.StraightCurve];
    private int _selected;

    public event Action<IReadOnlyList<CurvePoint>>? PointsChanged;

    public CurveEditor()
    {
        Focusable = true;
        ClipToBounds = false;
    }

    public void Load(IReadOnlyList<CurvePoint> points)
    {
        if (IsMouseCaptured || _points.SequenceEqual(points)) return;
        _points = [.. points];
        _selected = Math.Min(_selected, _points.Count - 1);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var line = TryFindResource("ControlStrokeColorDefaultBrush") as Brush ?? Brushes.Gray;
        var accent = SystemColors.AccentColorBrush;
        var grid = new Pen(line, 1);
        dc.DrawRectangle(Brushes.Transparent, IsKeyboardFocused ? new Pen(accent, 1) : grid, new Rect(RenderSize));
        for (var i = 1; i < 4; i++)
        {
            dc.DrawLine(grid, At(i / 4.0, 0), At(i / 4.0, 1));
            dc.DrawLine(grid, At(0, i / 4.0), At(1, i / 4.0));
        }

        var curve = ColorMath.Interpolator(_points);
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(At(0, curve(0)), false, false);
            for (var i = 1; i <= 100; i++) context.LineTo(At(i / 100.0, Math.Clamp(curve(i / 100.0), 0, 1)), true, true);
        }
        dc.DrawGeometry(null, new Pen(accent, 2), geometry);
        for (var i = 0; i < _points.Count; i++)
            dc.DrawEllipse(i == _selected && IsKeyboardFocused ? Brushes.White : accent, new Pen(accent, 2), At(_points[i].X, _points[i].Y), 5, 5);
    }

    private Point At(double x, double y) => new(x * ActualWidth, (1 - y) * ActualHeight);

    private int Hit(Point p) => _points.FindIndex(c => (At(c.X, c.Y) - p).Length < 12);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        var p = e.GetPosition(this);
        var hit = Hit(p);
        if (hit < 0 && _points.Count < 32)
        {
            var x = Math.Clamp(p.X / ActualWidth, 0.01, 0.99);
            hit = _points.FindIndex(c => c.X > x);
            _points.Insert(hit, new(x, 0));
        }
        if (hit < 0) return;
        _selected = hit;
        CaptureMouse();
        MoveSelected(p.X / ActualWidth, 1 - p.Y / ActualHeight);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!IsMouseCaptured) return;
        var p = e.GetPosition(this);
        MoveSelected(p.X / ActualWidth, 1 - p.Y / ActualHeight);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        if (Hit(e.GetPosition(this)) is var hit and >= 0) RemoveAt(hit);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var point = _points[_selected];
        switch (e.Key)
        {
            case Key.Left: _selected = Math.Max(0, _selected - 1); InvalidateVisual(); break;
            case Key.Right: _selected = Math.Min(_points.Count - 1, _selected + 1); InvalidateVisual(); break;
            case Key.Up: MoveSelected(point.X, point.Y + 0.01); break;
            case Key.Down: MoveSelected(point.X, point.Y - 0.01); break;
            case Key.Delete: RemoveAt(_selected); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnIsKeyboardFocusedChanged(DependencyPropertyChangedEventArgs e) => InvalidateVisual();

    // I due estremi si muovono solo in verticale, gli altri restano tra i vicini.
    private void MoveSelected(double x, double y)
    {
        var last = _points.Count - 1;
        x = _selected == 0 ? 0 : _selected == last ? 1
            : Math.Clamp(x, Math.Min(_points[_selected - 1].X + 0.005, _points[_selected + 1].X - 0.005), _points[_selected + 1].X - 0.005);
        _points[_selected] = new(x, Math.Clamp(y, 0, 1));
        Publish();
    }

    private void RemoveAt(int index)
    {
        if (index <= 0 || index >= _points.Count - 1) return;
        _points.RemoveAt(index);
        _selected = index - 1;
        Publish();
    }

    private void Publish()
    {
        InvalidateVisual();
        PointsChanged?.Invoke([.. _points]);
    }
}
