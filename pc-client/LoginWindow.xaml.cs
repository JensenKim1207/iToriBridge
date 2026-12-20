using System.Windows;
using System.Windows.Input;
using IToriBridge.Core;

namespace IToriBridge;

public partial class LoginWindow : Window
{
    private bool _signUp;
    private bool _done;

    public LoginWindow()
    {
        InitializeComponent();
        foreach (var c in Loc.Choices) LanguageBox.Items.Add(c.Name);
        LanguageBox.SelectedIndex = Array.FindIndex(Loc.Choices, c => c.Lang == Loc.I.Language);
        Loc.I.LanguageChanged += Refresh;
        Refresh();
        Closed += (_, _) => { Loc.I.LanguageChanged -= Refresh; if (!_done) Application.Current.Shutdown(); };
    }

    private void Refresh()
    {
        Heading.Text = Loc.T(_signUp ? "SignUp" : "SignIn");
        SubmitButton.Content = Loc.T(_signUp ? "SignUp" : "SignIn");
        SwitchText.Text = Loc.T(_signUp ? "SwitchToSignIn" : "SwitchToSignUp");
    }

    private void OnSwitch(object sender, RoutedEventArgs e) { _signUp = !_signUp; ErrorText.Text = ""; Refresh(); }
    private void OnPasswordKey(object sender, System.Windows.Input.KeyEventArgs e) { if (e.Key == Key.Enter) OnSubmit(sender, e); }

    private void OnLanguage(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (LanguageBox.SelectedIndex < 0) return;
        Loc.I.Language = Loc.Choices[LanguageBox.SelectedIndex].Lang;
        App.Settings.Language = Loc.I.Language;
        App.Settings.Save();
    }

    private async void OnSubmit(object sender, RoutedEventArgs e)
    {
        var email = EmailBox.Text.Trim();
        var pw = PasswordBox.Password;
        if (!email.Contains('@')) { ErrorText.Text = Loc.T("ErrEmail"); return; }
        if (pw.Length < 8) { ErrorText.Text = Loc.T("ErrWeak"); return; }
        SubmitButton.IsEnabled = false;
        ErrorText.Text = "";
        var r = _signUp ? await App.Api.RegisterAsync(email, pw) : await App.Api.LoginAsync(email, pw);
        SubmitButton.IsEnabled = true;
        if (!r.Ok || r.Token == null) { ErrorText.Text = ApiClient.Message(r.Error); return; }
        App.Session = new TokenStore.Session(r.Token, r.Email ?? email);
        TokenStore.Save(App.Session);
        App.UserId = r.UserId;
        App.MaxDevices = Math.Max(1, r.MaxDevices);
        App.Plan = r.Plan ?? (App.MaxDevices > 1 ? "paid" : "trial");
        _done = true;
        App.ShowMain(false);
        Close();
    }
}
