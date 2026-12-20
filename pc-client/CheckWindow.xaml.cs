using System.Windows;
using System.Windows.Media;
using IToriBridge.Core;

namespace IToriBridge;

public partial class CheckWindow : Window
{
    private sealed record Item(string Mark, System.Windows.Media.Brush Brush, string Text);
    public CheckWindow(IEnumerable<CheckLine> lines)
    {
        InitializeComponent();
        var good = (Brush)FindResource("Good");
        var bad = (Brush)FindResource("Bad");
        Lines.ItemsSource = lines.Select(l => new Item(l.Ok ? "✓" : "✕", l.Ok ? good : bad, l.Text)).ToList();
    }
    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
