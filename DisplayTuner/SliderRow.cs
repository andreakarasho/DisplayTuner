using System.ComponentModel;

namespace DisplayTuner;

/// <summary>Una riga con etichetta, cursore e valore.</summary>
sealed class SliderRow(string label, double min, double max, double neutral, Action<double> changed,
    double step = 1, string format = "+0;-0;0", string? hint = null) : INotifyPropertyChanged
{
    private double _value = neutral;
    private bool _enabled = true;

    public string Label => label;
    public double Min => min;
    public double Max => max;
    public double Step => step;
    public double LargeStep => step * 10;
    public double Neutral { get; } = neutral;
    public string? Hint => hint;
    public string Text => _value.ToString(format);

    public double Value
    {
        get => _value;
        set
        {
            if (Math.Abs(value - _value) < step / 100) return;
            Show(value);
            changed(value);
        }
    }

    public bool Enabled
    {
        get => _enabled;
        set { _enabled = value; Raise(nameof(Enabled)); }
    }

    /// <summary>Aggiorna il cursore senza trattarlo come una modifica dell'utente.</summary>
    public void Show(double value)
    {
        if (value == _value) return;
        _value = value;
        Raise(nameof(Value));
        Raise(nameof(Text));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string name) => PropertyChanged?.Invoke(this, new(name));
}
