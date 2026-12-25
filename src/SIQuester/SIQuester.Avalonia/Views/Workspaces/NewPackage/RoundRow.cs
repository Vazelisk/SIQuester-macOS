using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Workspaces.NewPackage;

/// <summary>
/// Describes a round in the list "what will be created".
/// </summary>
public sealed class RoundRow : ModelViewBase
{
    private readonly Action? _themeCountChanged;
    private int _themeCount;
    private string _prices;

    /// <param name="name">Round name.</param>
    /// <param name="themeCount">Number of themes.</param>
    /// <param name="prices">Prices of questions.</param>
    /// <param name="isFinal">Is it a final round.</param>
    /// <param name="themeCountChanged">Called when the number of themes is changed. Null when it cannot be changed here.</param>
    internal RoundRow(string name, int themeCount, string prices, bool isFinal = false, Action? themeCountChanged = null)
    {
        Name = name;
        IsFinal = isFinal;
        _themeCount = themeCount;
        _prices = prices;
        _themeCountChanged = themeCountChanged;
    }

    public string Name { get; }

    public bool IsFinal { get; }

    /// <summary>
    /// Can the number of themes be changed.
    /// </summary>
    public bool IsEditable => _themeCountChanged != null;

    public int ThemeCount
    {
        get => _themeCount;
        set
        {
            if (_themeCount != value)
            {
                _themeCount = value;
                OnPropertyChanged();
                _themeCountChanged?.Invoke();
            }
        }
    }

    public string Prices
    {
        get => _prices;
        internal set
        {
            if (_prices != value)
            {
                _prices = value;
                OnPropertyChanged();
            }
        }
    }
}
