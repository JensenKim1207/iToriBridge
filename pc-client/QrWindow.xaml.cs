using System.Windows;
using IToriBridge.Core;

namespace IToriBridge;

public partial class QrWindow : Window
{
    public QrWindow(string address)
    {
        InitializeComponent();
        AddressText.Text = address;
        // The iPhone app accepts a pasted "host:port" value; the QR carries exactly that text.
        QrImg.Source = QrImage.Create(address);
    }
    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
