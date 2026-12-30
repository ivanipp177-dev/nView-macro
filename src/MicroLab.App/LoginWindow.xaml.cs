using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace MicroLab.App;

public partial class LoginWindow : Window
{
    private readonly AccessControlStore _store;
    private readonly DispatcherTimer _superKeyTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private string? _superKeyPath;

    public LoginWindow(AccessControlStore store, string? defaultAccountId = null)
    {
        InitializeComponent();
        _store = store;
        var accounts = store.GetAccounts();
        AccountComboBox.ItemsSource = accounts;
        AccountComboBox.SelectedItem = accounts.FirstOrDefault(account => account.Id == defaultAccountId)
            ?? accounts.FirstOrDefault(account => account.Role == AccessRole.Demo)
            ?? accounts.FirstOrDefault(account => account.UserName == "Admin");
        Loaded += (_, _) => PasswordInput.Focus();
        PreviewKeyDown += OnPreviewKeyDown;
        _superKeyTimer.Tick += (_, _) => RefreshSuperKey();
        Loaded += (_, _) =>
        {
            RefreshSuperKey();
            _superKeyTimer.Start();
        };
        Closed += (_, _) => _superKeyTimer.Stop();
    }

    public AuthenticatedIdentity? Identity { get; private set; }

    private void AccountSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        bool hasAccountPassword = AccountComboBox.SelectedItem is AccountSummary { HasPassword: true };
        PasswordInput.IsEnabled = hasAccountPassword;
        if (!hasAccountPassword) PasswordInput.Clear();
        HintText.Text = AccountComboBox.SelectedItem switch
        {
            AccountSummary { Role: AccessRole.Demo } => "Демо-вход без пароля не открывает раздел «Методики».",
            AccountSummary { HasPassword: false } => "Для этой учётной записи пароль не задан; нажмите «Войти».",
            _ => "Введите пароль учётной записи.",
        };
    }

    private void PasswordChanged(object sender, RoutedEventArgs e) => LoginButton.IsEnabled = AccountComboBox.SelectedItem is not null;

    private void Login_Click(object sender, RoutedEventArgs e)
    {
        if (AccountComboBox.SelectedValue is not string accountId) return;
        AuthenticatedIdentity? identity = _store.Authenticate(accountId, PasswordInput.Password);
        if (identity is null)
        {
            MessageBox.Show(this, _store.LastAuthenticationFailure ?? "Неверный пользователь или пароль.",
                "Вход", MessageBoxButton.OK, MessageBoxImage.Warning);
            PasswordInput.Clear();
            PasswordInput.Focus();
            return;
        }
        CompleteLogin(identity);
    }

    // Скрытый вход Super: в меню и в списке учётных записей Super не отображается.
    // Показ панели — Ctrl+Alt+S; USB-ключ на съёмном диске показывает панель сам (таймер).

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool superShortcut = e.Key == Key.S
            && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt))
                == (ModifierKeys.Control | ModifierKeys.Alt);
        if (!superShortcut) return;
        e.Handled = true;
        SetSuperPanelVisible(SuperPanel.Visibility != Visibility.Visible, focusPassword: true);
    }

    private void SetSuperPanelVisible(bool visible, bool focusPassword)
    {
        SuperPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        Height = visible ? 400 : 280;
        if (visible && focusPassword) SuperPasswordInput.Focus();
    }

    private void RefreshSuperKey()
    {
        _superKeyPath = _store.FindSuperKeyFile();
        SuperKeyHint.Visibility = _superKeyPath is not null ? Visibility.Visible : Visibility.Collapsed;
        if (_superKeyPath is not null && SuperPanel.Visibility != Visibility.Visible)
            SetSuperPanelVisible(visible: true, focusPassword: false);
    }

    private void SuperPassword_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        LoginAsSuper();
    }

    private void SuperLogin_Click(object sender, RoutedEventArgs e) => LoginAsSuper();

    private void LoginAsSuper()
    {
        // USB-ключ перепроверяем в момент входа: флешку могли вынуть или вставить.
        _superKeyPath = _store.FindSuperKeyFile() ?? _superKeyPath;
        AuthenticatedIdentity? identity = _superKeyPath is not null
            ? _store.AuthenticateSuperWithKey(_superKeyPath)
            : _store.AuthenticateSuper(SuperPasswordInput.Password);
        if (identity is null)
        {
            MessageBox.Show(this, _store.LastAuthenticationFailure ?? "Неверный пользователь или пароль.",
                "Вход Super", MessageBoxButton.OK, MessageBoxImage.Warning);
            SuperPasswordInput.Clear();
            SuperPasswordInput.Focus();
            return;
        }
        CompleteLogin(identity);
    }

    private void CompleteLogin(AuthenticatedIdentity identity)
    {
        Identity = identity;
        if (Identity.MustChangePassword)
        {
            var change = new ChangePasswordWindow(_store, Identity.Id) { Owner = this };
            if (change.ShowDialog() != true)
            {
                Identity = null;
                return;
            }
            Identity = Identity with { MustChangePassword = false };
        }
        DialogResult = true;
    }
}
