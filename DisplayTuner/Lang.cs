using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace DisplayTuner;

public enum Language { System, Italian, English }

/// <summary>Lingua dell'interfaccia. I testi sono scritti nelle due lingue nel punto in cui servono.</summary>
static class Lang
{
    private static Language _choice;

    /// <summary>System segue Windows: italiano se Windows è in italiano, altrimenti inglese.</summary>
    public static Language Choice
    {
        get => _choice;
        set
        {
            if (value == _choice) return;
            _choice = value;
            Changed?.Invoke();
        }
    }

    public static event Action? Changed;

    public static string T(string italian, string english) => Choice switch
    {
        Language.Italian => italian,
        Language.English => english,
        _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "it" ? italian : english,
    };
}

/// <summary>Testo che si aggiorna da solo quando cambia la lingua. Dura quanto l'app: non si stacca mai dall'evento.</summary>
sealed class Text : INotifyPropertyChanged
{
    private readonly string _italian, _english;

    public Text(string italian, string english)
    {
        (_italian, _english) = (italian, english);
        Lang.Changed += () => PropertyChanged?.Invoke(this, new(nameof(Value)));
    }

    public string Value => Lang.T(_italian, _english);
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>In XAML: {local:Tr 'Applica', 'Apply'}</summary>
sealed class TrExtension(string italian, string english) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider services) =>
        new Binding(nameof(Text.Value)) { Source = new Text(italian, english) }.ProvideValue(services);
}
